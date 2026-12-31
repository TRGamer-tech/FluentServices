namespace FluentServices.Services;

/// <summary>
/// Carries out commands, one service after the other, and waits for each to get to its new state.
/// Windows itself only passes a request on to a service: it neither waits for it nor stops the
/// services that are in the way.
/// </summary>
/// <remarks>It keeps the calling thread for as long as that takes, which can be minutes.</remarks>
public sealed class ServiceCommandRunner
{
    /// <summary>How long a service may take over one step before it counts as stuck, unless it asks for more.</summary>
    internal static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);

    /// <summary>The most a service gets by asking for more.</summary>
    internal static readonly TimeSpan MostPatience = TimeSpan.FromMinutes(3);

    /// <summary>
    /// The time between two looks at a service. Most are where they were to go within a few
    /// milliseconds, so the first look comes soon, and every further one after twice the time.
    /// </summary>
    internal static readonly TimeSpan FirstPause = TimeSpan.FromMilliseconds(20), LongestPause = TimeSpan.FromMilliseconds(200);

    private readonly IServiceStore _store;
    private readonly TimeProvider _time;
    private readonly Action<TimeSpan> _wait;

    /// <param name="wait">Lets time pass between two looks at a service; a test moves its clock instead.</param>
    public ServiceCommandRunner(IServiceStore store, TimeProvider? time = null, Action<TimeSpan>? wait = null)
    {
        _store = store;
        _time = time ?? TimeProvider.System;
        _wait = wait ?? Thread.Sleep;
    }

    /// <summary>
    /// Does what <paramref name="command"/> says to each of its services. One that fails does not
    /// keep the others from having their turn.
    /// </summary>
    /// <returns>The services that failed; none when all is well.</returns>
    public IReadOnlyList<ServiceFailure> Run(ServiceCommand command)
    {
        var failures = new List<ServiceFailure>();
        var restarted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string service in command.Services)
        {
            try
            {
                switch (command.Verb)
                {
                    case ServiceVerb.Start: Start(service); break;
                    case ServiceVerb.Stop: Stop(service); break;
                    case ServiceVerb.Restart: Restart(service, restarted); break;
                    case ServiceVerb.Pause: Pause(service); break;
                    case ServiceVerb.Resume: Resume(service); break;
                    case ServiceVerb.Configure: Configure(service, command); break;
                }
            }
            catch (ServiceException ex)
            {
                failures.Add(new ServiceFailure(service, ex.Code));
            }
        }
        return failures;
    }

    // Windows starts the services this one needs by itself.
    private void Start(string service)
    {
        ServiceState state = Settled(service).State;
        if (state == ServiceState.Running) return;
        if (state == ServiceState.Paused)
        {
            Resume(service);
            return;
        }

        try
        {
            _store.Start(service);
        }
        catch (ServiceException ex) when (ex.Code == ServiceErrors.AlreadyRunning)
        {
            // Somebody else was faster.
        }
        WaitFor(service, ServiceState.Running);
    }

    private void Stop(string service)
    {
        RequireStopping(service, ServiceAccess.Stop);
        StopWithDependents(service, []);
    }

    private void Restart(string service, HashSet<string> restarted)
    {
        // Restarted already, because a service that is part of the same command needed it to.
        if (restarted.Contains(service)) return;

        // A service that is not running is simply started, as somebody who restarts it wants it to run.
        if (Settled(service).State == ServiceState.Stopped)
        {
            Start(service);
            return;
        }

        RequireStopping(service, ServiceAccess.Start | ServiceAccess.Stop);
        var stopped = new List<string>();
        try
        {
            StopWithDependents(service, stopped);
        }
        catch (ServiceException) when (stopped.Count > 0)
        {
            // The service itself still runs, and what was stopped for it gets to run again.
            StartAgain(stopped);
            throw;
        }

        Start(service);
        restarted.Add(service);
        stopped.Remove(service);
        restarted.UnionWith(stopped);
        if (StartAgain(stopped) is { } failure) throw failure;
    }

    /// <summary>Starts services in the opposite order of stopping them. One that fails does not keep back the others.</summary>
    /// <returns>What the first one that failed said.</returns>
    private ServiceException? StartAgain(IEnumerable<string> stopped)
    {
        ServiceException? failure = null;
        foreach (string service in stopped.Reverse())
        {
            try
            {
                Start(service);
            }
            catch (ServiceException ex)
            {
                failure ??= ex;
            }
        }
        return failure;
    }

    private void Pause(string service)
    {
        if (Settled(service).State == ServiceState.Paused) return;
        _store.Pause(service);
        WaitFor(service, ServiceState.Paused);
    }

    private void Resume(string service)
    {
        if (Settled(service).State == ServiceState.Running) return;
        _store.Resume(service);
        WaitFor(service, ServiceState.Running);
    }

    private void Configure(string service, ServiceCommand command)
    {
        ServiceAccess access = ServiceAccess.Configure;
        if (command.Recovery is { RestartsService: true }) access |= ServiceAccess.Start;
        _store.RequireAccess(service, access);

        if (command.Startup is { } startup) _store.SetStartup(service, startup);
        if (command.Recovery is { } recovery) _store.SetRecovery(service, recovery);
    }

    /// <summary>
    /// Asks for the right to stop the service and all that has to be stopped with it, before the
    /// first of them is: otherwise a refusal half way would leave some stopped for nothing.
    /// </summary>
    private void RequireStopping(string service, ServiceAccess access)
    {
        _store.RequireAccess(service, access);
        foreach (ServiceStatus dependent in _store.GetDependents(service, runningOnly: true)) _store.RequireAccess(dependent.Name, access);
    }

    /// <param name="stopped">Gets the names of the services that were stopped, in that order.</param>
    private void StopWithDependents(string service, List<string> stopped)
    {
        // Windows names the ones that need this service through others as well, and all of them in the right order.
        foreach (ServiceStatus dependent in _store.GetDependents(service, runningOnly: true)) StopOne(dependent.Name, stopped);
        StopOne(service, stopped);
    }

    private void StopOne(string service, List<string> stopped)
    {
        if (Settled(service).State == ServiceState.Stopped) return;
        try
        {
            _store.Stop(service);
        }
        catch (ServiceException ex) when (ex.Code == ServiceErrors.NotRunning)
        {
            return; // It ended by itself in the meantime.
        }
        WaitFor(service, ServiceState.Stopped);
        stopped.Add(service);
    }

    /// <summary>Waits until the service is not on its way to another state. It takes no requests before that.</summary>
    private ServiceStatus Settled(string service) => Watch(service, status => !status.State.IsPending());

    private void WaitFor(string service, ServiceState wanted)
    {
        ServiceStatus status = Watch(service, status =>
            status.State == wanted
            // Nothing leads from here to where it was to go: the service has ended instead.
            || status.State == ServiceState.Stopped);
        if (status.State == wanted) return;

        throw new ServiceException(service, status.ExitCode != 0 ? status.ExitCode : ServiceErrors.NotRunning);
    }

    /// <summary>
    /// Looks at the service until it is as it should be. While it is on its way to another state, a
    /// service counts up now and then to show that it gets on with it, and says how long the next
    /// step may take. So it gets its time anew with every step.
    /// </summary>
    /// <exception cref="ServiceException">It got stuck: <see cref="ServiceErrors.TimedOut"/>.</exception>
    private ServiceStatus Watch(string service, Func<ServiceStatus, bool> isDone)
    {
        (ServiceState State, int Progress)? seen = null;
        long since = _time.GetTimestamp();
        TimeSpan pause = FirstPause;
        while (true)
        {
            ServiceStatus status = _store.GetStatus(service);
            if (isDone(status)) return status;

            if (seen != (status.State, status.Progress))
            {
                seen = (status.State, status.Progress);
                since = _time.GetTimestamp();
            }

            TimeSpan patience = status.NextStepWithin > Patience ? status.NextStepWithin : Patience;
            if (patience > MostPatience) patience = MostPatience;
            if (_time.GetElapsedTime(since) > patience) throw new ServiceException(service, ServiceErrors.TimedOut);
            _wait(pause);
            pause = pause * 2 < LongestPause ? pause * 2 : LongestPause;
        }
    }
}
