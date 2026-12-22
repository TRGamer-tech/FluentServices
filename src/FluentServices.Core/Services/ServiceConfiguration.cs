namespace FluentServices.Services;

/// <summary>How a service is set up. Unlike its state, it rarely changes.</summary>
public sealed record ServiceConfiguration
{
    /// <summary>Stands for a service whose set-up Windows does not let the app read.</summary>
    public static ServiceConfiguration Unreadable { get; } = new() { Startup = StartupType.Unknown };

    public StartupType Startup { get; init; }

    /// <summary>
    /// Windows also starts, and often stops, the service on certain events, such as a device being
    /// plugged in. An automatic service like that is not amiss when it is not running.
    /// </summary>
    public bool HasTriggers { get; init; }

    public string Description { get; init; } = "";

    /// <summary>The account it runs as, the way Windows writes it, e.g. "LocalSystem" or "NT AUTHORITY\LocalService".</summary>
    public string Account { get; init; } = "";

    /// <summary>The program Windows starts for the service, with its arguments.</summary>
    public string CommandLine { get; init; } = "";

    /// <summary>The names of the services that have to run before this one can.</summary>
    public ValueList<string> DependsOn { get; init; } = [];

    /// <summary>False for <see cref="Unreadable"/>.</summary>
    public bool IsReadable => Startup != StartupType.Unknown;
}
