namespace FluentServices.Services;

/// <summary>What the caller is going to ask of a service, for <see cref="IServiceStore.RequireAccess"/>.</summary>
[Flags]
public enum ServiceAccess
{
    Start = 1,
    Stop = 2,
    PauseAndResume = 4,
    Configure = 8
}

/// <summary>
/// The services of this computer, as Windows' Service Control Manager has them. Every method
/// throws a <see cref="ServiceException"/> when Windows refuses. The requests return as soon as Windows has
/// passed them on; see <see cref="ServiceCommandRunner"/> for what waits until they are carried out.
/// </summary>
public interface IServiceStore
{
    /// <summary>All services with what they are doing, in one quick question. Drivers are not among them.</summary>
    IReadOnlyList<ServiceStatus> GetStatuses();

    ServiceStatus GetStatus(string service);

    /// <summary>How the service is set up. <see cref="ServiceConfiguration.Unreadable"/> if Windows does not say; this does not throw for lack of rights.</summary>
    ServiceConfiguration GetConfiguration(string service);

    RecoverySettings GetRecovery(string service);

    /// <summary>The services that need this one, also through others, in the order they have to be stopped in.</summary>
    IReadOnlyList<ServiceStatus> GetDependents(string service, bool runningOnly);

    /// <summary>Makes sure that Windows lets this process do all of <paramref name="access"/>, without doing any of it.</summary>
    void RequireAccess(string service, ServiceAccess access);

    void Start(string service);
    void Stop(string service);
    void Pause(string service);
    void Resume(string service);
    void SetStartup(string service, StartupType startup);
    void SetRecovery(string service, RecoverySettings recovery);
}
