using System.Text.Json;
using FluentServices.History;
using FluentServices.Services;

namespace FluentServices.Cli;

/// <summary>
/// The app's command line: list services, start, stop, restart, pause and resume them, change when
/// they start, and export what became of one. It works without a window and answers through its
/// exit code, so scripts can use it. It never asks for administrator rights: a script has nobody to answer.
/// </summary>
public sealed class CommandLine(IServiceStore store, ServiceCommandRunner runner, IServiceHistory history, TextWriter output)
{
    public const int Success = 0;
    public const int Failed = 1;
    public const int UsageError = 2;

    /// <summary>Where a history goes when no file is named: into the current folder.</summary>
    internal const string DefaultHistoryFile = "history.csv";

    /// <summary>The most events one export holds: the newest ones. When this is reached, the export says so.</summary>
    internal const int MostEventsExported = 50_000;

    /// <summary>Lets --stop and --restart also stop the running services that depend on the one named.</summary>
    internal const string WithDependents = "--with-dependents";

    // Switches other programs start the app with: the updater's hooks, a clicked notification,
    // and the app starting itself. They are not for people, and not for the command line.
    private static readonly string[] NotCommands =
        ["--squirrel-", "--veloapp-", "-toastactivated", "-embedding", "----appnotificationactivated", AppArguments.AfterRestart, AppArguments.ElevatedCommand];

    private static readonly Dictionary<string, StartupType> StartupTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["automatic"] = StartupType.Automatic,
        ["delayed"] = StartupType.AutomaticDelayed,
        ["manual"] = StartupType.Manual,
        ["disabled"] = StartupType.Disabled
    };

    // Leave the encoder alone: it escapes everything that is not ASCII. The answer goes out in the
    // code page of the console, which lacks some letters and is not what a reader of JSON expects.
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    /// <summary>
    /// True when the arguments are meant for the command line. That includes switches it does not
    /// know: a typo should be told so, not answered by opening the window.
    /// </summary>
    public static bool Handles(IReadOnlyList<string> arguments)
    {
        if (arguments.Count == 0) return false;
        string first = arguments[0].ToLowerInvariant();
        if (NotCommands.Any(first.StartsWith)) return false;
        return first.StartsWith('-') || first.StartsWith('/');
    }

    /// <returns>The process exit code.</returns>
    public int Run(IReadOnlyList<string> arguments)
    {
        string command = arguments.Count > 0 ? arguments[0].ToLowerInvariant() : "";
        string[] rest = [.. arguments.Skip(1)];
        try
        {
            return command switch
            {
                "--list" when rest.Length == 0 => List(),
                "--start" when Names(rest) is { } names => Control(ServiceVerb.Start, names, "Started"),
                "--stop" when Names(rest, WithDependents) is { } names => Control(ServiceVerb.Stop, names, "Stopped", rest.Contains(WithDependents, StringComparer.OrdinalIgnoreCase)),
                "--restart" when Names(rest, WithDependents) is { } names => Control(ServiceVerb.Restart, names, "Restarted", rest.Contains(WithDependents, StringComparer.OrdinalIgnoreCase)),
                "--pause" when Names(rest) is { } names => Control(ServiceVerb.Pause, names, "Paused"),
                "--resume" when Names(rest) is { } names => Control(ServiceVerb.Resume, names, "Resumed"),
                "--set-startup" when rest.Length == 2 && StartupTypes.TryGetValue(rest[1], out StartupType startup) => SetStartup(rest[0], startup),
                "--export-history" when rest.Length == 1 => ExportHistory(rest[0], DefaultHistoryFile),
                "--export-history" when rest.Length == 3 && rest[1].Equals("--output", StringComparison.OrdinalIgnoreCase) => ExportHistory(rest[0], rest[2]),
                "--help" or "-h" or "/?" => Help(),
                _ => NotUnderstood(arguments)
            };
        }
        catch (Exception ex)
        {
            // Whatever Windows answered goes to the caller as text and a failing exit code.
            output.WriteLine($"Error: {ex.Message}");
            return Failed;
        }
    }

    /// <summary>The services named; null when there are none or one of them looks like a switch that is not <paramref name="allowed"/>.</summary>
    private static string[]? Names(string[] arguments, string? allowed = null)
    {
        string[] names = [.. arguments.Where(argument => !argument.Equals(allowed, StringComparison.OrdinalIgnoreCase))];
        return names.Length > 0 && !names.Any(name => name.StartsWith("--", StringComparison.Ordinal)) ? names : null;
    }

    private int List()
    {
        output.WriteLine(JsonSerializer.Serialize(store.GetStatuses().OrderBy(service => service.Name, StringComparer.OrdinalIgnoreCase).Select(service =>
        {
            ServiceConfiguration configuration = ConfigurationOf(service.Name);
            return new
            {
                service.Name,
                service.DisplayName,
                State = service.State.ToString(),
                StartupType = configuration.Startup.ToString(),
                configuration.HasTriggers,
                configuration.Account,
                service.ProcessId,
                configuration.CommandLine
            };
        }), Json));
        return Success;
    }

    private ServiceConfiguration ConfigurationOf(string service)
    {
        try
        {
            return store.GetConfiguration(service);
        }
        catch (ServiceException)
        {
            // Removed since it was listed, or in a state Windows finds no words for. The others are listed all the same.
            return ServiceConfiguration.Unreadable;
        }
    }

    private int Control(ServiceVerb verb, string[] names, string done, bool withDependents = true)
    {
        ServiceStatus?[] services = [.. names.Select(Find)];
        string[] named = [.. services.OfType<ServiceStatus>().Select(service => service.Name).Distinct(StringComparer.OrdinalIgnoreCase)];

        // What kept a service from being started, stopped and so on. One it happens to does not keep the others from having their turn.
        var problems = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string service in withDependents ? [] : named)
        {
            try
            {
                // One that is named as well is no surprise.
                string[] others = [.. store.GetDependents(service, runningOnly: true).Select(dependent => dependent.Name).Except(named, StringComparer.OrdinalIgnoreCase)];
                if (others.Length > 0)
                    problems[service] = $"Not {done.ToLowerInvariant()}: {service}. Running services depend on it: {string.Join(", ", others)}. Add {WithDependents} to include them.";
            }
            catch (ServiceException ex)
            {
                problems[service] = Describe(new ServiceFailure(service, ex.Code));
            }
        }

        // All in one command: what is restarted on account of another one is then not restarted once more for itself.
        string[] rest = [.. named.Where(service => !problems.ContainsKey(service))];
        if (rest.Length > 0)
            foreach (ServiceFailure failure in runner.Run(new ServiceCommand(verb, rest))) problems[failure.Service] = Describe(failure);

        for (int i = 0; i < names.Length; i++)
        {
            output.WriteLine(services[i] is not { } service ? $"Service not found: {names[i]}"
                : problems.TryGetValue(service.Name, out string? problem) ? problem
                : $"{done}: {service.Name}");
        }
        return problems.Count == 0 && !services.Contains(null) ? Success : Failed;
    }

    private int SetStartup(string name, StartupType startup)
    {
        if (Find(name) is not { } service)
        {
            output.WriteLine($"Service not found: {name}");
            return Failed;
        }
        if (runner.Run(new ServiceCommand(ServiceVerb.Configure, [service.Name]) { Startup = startup }) is [{ } failure, ..])
        {
            output.WriteLine(Describe(failure));
            return Failed;
        }
        output.WriteLine($"Startup type of {service.Name}: {startup}");
        return Success;
    }

    private static string Describe(ServiceFailure failure) => failure.Code == ServiceErrors.AccessDenied
        ? $"Access denied: {failure.Service}. Run the command as administrator."
        : $"Failed: {failure.Service}. {ServiceErrors.TextOf(failure.Code)} ({failure.Code})";

    private int ExportHistory(string name, string file)
    {
        if (Find(name) is not { } status)
        {
            output.WriteLine($"Service not found: {name}");
            return Failed;
        }

        var service = new ServiceInfo(status, ServiceConfiguration.Unreadable, ServiceProgram.Unknown);
        IReadOnlyList<ServiceEvent> events = history.GetEvents(MostEventsExported, since: null, service);
        File.WriteAllBytes(file, HistoryText.ToCsv(events, service.Name, TimeZoneInfo.Local));
        output.WriteLine($"Exported {events.Count} events of {service.Name} to {Path.GetFullPath(file)}");
        if (events.Count == MostEventsExported) output.WriteLine("That is the most one export holds: older events were left out.");
        return Success;
    }

    /// <summary>A service by the name that identifies it, or else by the one people know it by, unless several share that.</summary>
    private ServiceStatus? Find(string name)
    {
        IReadOnlyList<ServiceStatus> services = store.GetStatuses();
        if (services.FirstOrDefault(service => service.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } exact) return exact;

        List<ServiceStatus> byDisplayName = [.. services.Where(service => service.DisplayName.Equals(name, StringComparison.OrdinalIgnoreCase)).Take(2)];
        return byDisplayName.Count == 1 ? byDisplayName[0] : null;
    }

    private int NotUnderstood(IReadOnlyList<string> arguments)
    {
        output.WriteLine($"Unknown or incomplete command: {string.Join(' ', arguments)}");
        Help();
        return UsageError;
    }

    private int Help()
    {
        output.WriteLine("FluentServices.exe usage:");
        output.WriteLine("  --list                    List all services as JSON");
        output.WriteLine("  --start <service>...      Start services, e.g. --start Spooler");
        output.WriteLine("  --stop <service>...       Stop services");
        output.WriteLine("  --restart <service>...    Stop services and start them again");
        output.WriteLine($"      {WithDependents}     With --stop and --restart: include the running services that depend on them");
        output.WriteLine("  --pause <service>...      Pause services that can be paused");
        output.WriteLine("  --resume <service>...     Let paused services run on");
        output.WriteLine("  --set-startup <service> <automatic|delayed|manual|disabled>");
        output.WriteLine("                            Change when Windows starts a service");
        output.WriteLine("  --export-history <service> [--output <file>]");
        output.WriteLine($"                            Write what the event log has about a service to a CSV file, {DefaultHistoryFile} unless a file is named");
        output.WriteLine("  --help                    Show this text");
        output.WriteLine("A service goes by its name (Spooler) or its display name (\"Print Spooler\"). Commands that change one need administrator rights.");
        output.WriteLine("Exit code: 0 on success, 1 when the command failed, 2 when it was not understood.");
        output.WriteLine("Shells may not wait for it: in PowerShell, pipe the output on (e.g. | Out-Host); cmd waits in batch files only.");
        return Success;
    }
}
