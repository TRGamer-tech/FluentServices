using System.ComponentModel;
using System.Diagnostics;

namespace FluentServices.Services;

/// <summary>
/// Has a command carried out with administrator rights that this process does not have. Windows
/// asks the user for them.
/// </summary>
public interface IElevation
{
    /// <returns>The services that failed; null when the user said no.</returns>
    Task<IReadOnlyList<ServiceFailure>?> RunAsync(ServiceCommand command);
}

/// <summary>
/// Starts the app a second time, as administrator and without a window, for a single command. The
/// app itself keeps running without those rights, and looking at services never asks for any.
/// </summary>
/// <remarks>
/// What came of the command is told by the exit code alone. A file or a pipe between the two
/// processes would be one more thing that a process with administrator rights takes from one
/// without them.
/// </remarks>
public sealed class ElevatedCommand : IElevation
{
    public async Task<IReadOnlyList<ServiceFailure>?> RunAsync(ServiceCommand command)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!, [AppArguments.ElevatedCommand, command.ToText()])
        {
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden
        };
        try
        {
            // Returns only once the user has answered, so it must not keep the UI waiting.
            using Process process = await Task.Run(() => Process.Start(start)) ?? throw new Win32Exception(ServiceErrors.Unspecified);
            await process.WaitForExitAsync();
            return ElevatedResult.Read(process.ExitCode, command.Services);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ServiceErrors.Cancelled)
        {
            return null;
        }
        catch (Win32Exception ex)
        {
            Serilog.Log.Error(ex, "The app could not be started as administrator");
            return [.. command.Services.Select(service => new ServiceFailure(service, ex.NativeErrorCode))];
        }
    }

    /// <summary>In the process with administrator rights: carries out the command.</summary>
    /// <param name="text">What <see cref="ServiceCommand.ToText"/> wrote.</param>
    /// <returns>The exit code for the process that is waiting, see <see cref="ElevatedResult"/>.</returns>
    public static int Run(string text, IServiceStore store)
    {
        try
        {
            return ServiceCommand.Parse(text) is { } command
                ? ElevatedResult.Write(new ServiceCommandRunner(store).Run(command), command.Services)
                : ElevatedResult.NotUnderstood;
        }
        catch (Exception)
        {
            // Nobody sees this process. The one that waits for it says that the command failed.
            return ElevatedResult.NotUnderstood;
        }
    }
}

/// <summary>
/// The outcome of a command as an exit code. It has room for how many services failed, which was the
/// first of them and with which error. For a command with a single service, the usual case, that
/// is everything there is to know.
/// </summary>
internal static class ElevatedResult
{
    /// <summary>The command could not be carried out at all.</summary>
    public const int NotUnderstood = 0x7F00_0000 | ServiceErrors.Unspecified;

    // From the right: 16 bits for the error, 8 for the place of the first failure, 7 for the number of
    // failures. A place beyond the 255th service is told as FarBack.
    private const int FarBack = 0xFF, MostCount = 0x7E;

    public static int Write(IReadOnlyList<ServiceFailure> failures, IReadOnlyList<string> services)
    {
        if (failures.Count == 0) return 0;

        int place = Math.Min(FarBack, services.TakeWhile(service => service != failures[0].Service).Count());
        // The errors of Windows about services have four digits. One that does not fit, and one of
        // zero that would read as none, are told without their number.
        int code = failures[0].Code is > 0 and <= 0xFFFF ? failures[0].Code : ServiceErrors.Unspecified;
        return Math.Min(MostCount, failures.Count) << 24 | place << 16 | code;
    }

    /// <summary>
    /// The failures an exit code tells of. The first one has its error and, unless it is far back in
    /// a long list, its name. Those after it have neither: they carry an empty name and the error 0.
    /// </summary>
    public static IReadOnlyList<ServiceFailure> Read(int exitCode, IReadOnlyList<string> services)
    {
        if (exitCode == 0) return [];

        // Also what a process ends with that crashed or was ended from outside: those numbers are negative or make no sense here.
        int count = exitCode >> 24, place = exitCode >> 16 & 0xFF, code = exitCode & 0xFFFF;
        if (exitCode < 0 || count is 0 or > MostCount || count > services.Count || code == 0 || (place != FarBack && place >= services.Count))
            return [.. services.Select(service => new ServiceFailure(service, ServiceErrors.Unspecified))];

        string first = place == FarBack ? "" : services[place];
        return [new ServiceFailure(first, code), .. Enumerable.Repeat(new ServiceFailure("", 0), Math.Min(count, services.Count) - 1)];
    }
}
