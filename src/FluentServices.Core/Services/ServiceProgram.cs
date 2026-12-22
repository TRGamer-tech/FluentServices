using System.Collections.Concurrent;
using System.Diagnostics;

namespace FluentServices.Services;

/// <summary>The file a service lives in, and the company that made it.</summary>
/// <param name="File">
/// The program, or for a service that shares a host process of Windows the library with the service
/// itself. Empty when it is not known.
/// </param>
/// <param name="Company">What the file says about its maker; empty when it says nothing or cannot be read.</param>
public sealed record ServiceProgram(string File, string Company)
{
    public static ServiceProgram Unknown { get; } = new("", "");

    /// <summary>
    /// True for the services of Windows and of other Microsoft products. A file that does not say
    /// who made it counts as somebody else's: that is what one wants to be shown.
    /// </summary>
    public bool IsFromMicrosoft => Company.Contains("Microsoft", StringComparison.OrdinalIgnoreCase);
}

/// <summary>Finds out which program a service is.</summary>
public interface IServicePrograms
{
    /// <param name="service">Name of the service.</param>
    /// <param name="commandLine">What Windows starts for it, see <see cref="ServiceConfiguration.CommandLine"/>.</param>
    ServiceProgram Find(string service, string commandLine);
}

/// <summary>Looks at the files of this computer. A file is read once: neither its place nor its maker changes while the app runs.</summary>
public sealed class WindowsServicePrograms : IServicePrograms
{
    private const string Services = @"SYSTEM\CurrentControlSet\Services\";

    private readonly ConcurrentDictionary<string, string> _companies = new(StringComparer.OrdinalIgnoreCase);

    public ServiceProgram Find(string service, string commandLine)
    {
        string file = ProgramPath.Of(commandLine, System.IO.File.Exists);
        if (file.Length == 0) return ServiceProgram.Unknown;

        // Most services of Windows share the program svchost.exe, which loads the library that is the service.
        if (Path.GetFileName(file).Equals("svchost.exe", StringComparison.OrdinalIgnoreCase) && LibraryOf(service) is { Length: > 0 } library) file = library;
        return new ServiceProgram(file, _companies.GetOrAdd(file, CompanyOf));
    }

    private static string? LibraryOf(string service)
    {
        try
        {
            // Nearly all name it in the key Parameters, a few in the service's own.
            using var parameters = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(Services + service + @"\Parameters");
            if (parameters?.GetValue("ServiceDll") is string library) return library;
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(Services + service);
            return key?.GetValue("ServiceDll") as string;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return null; // Some services keep this to administrators. The host program has to do then.
        }
    }

    private static string CompanyOf(string file)
    {
        try
        {
            return FileVersionInfo.GetVersionInfo(file).CompanyName?.Trim() ?? "";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return "";
        }
    }
}
