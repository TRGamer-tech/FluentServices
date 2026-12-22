namespace FluentServices.Services;

/// <summary>Everything the list knows about one service, as an immutable snapshot.</summary>
/// <param name="Program">The file that holds the service, and whose it is.</param>
public sealed record ServiceInfo(ServiceStatus Status, ServiceConfiguration Configuration, ServiceProgram Program)
{
    public string Name => Status.Name;
    public string DisplayName => Status.DisplayName;
    public ServiceState State => Status.State;
    public StartupType Startup => Configuration.Startup;

    /// <summary>
    /// The name to remember the service by. The copy of a service for one user has another name
    /// after every sign-in; the part before its last underscore stays.
    /// </summary>
    public string LastingName =>
        Status.IsPerUser && Name.LastIndexOf('_') is > 0 and var at ? Name[..at] : Name;

    /// <summary>
    /// True for a service that starts with Windows and yet is stopped, although no trigger explains
    /// that and Windows has had the time to start it. Some do so on purpose, because their work is
    /// done; often something went wrong.
    /// </summary>
    public bool ShouldBeRunning =>
        State == ServiceState.Stopped
        && Startup is StartupType.Automatic or StartupType.AutomaticDelayed
        && !Configuration.HasTriggers
        && !Status.IsYetToStart;
}
