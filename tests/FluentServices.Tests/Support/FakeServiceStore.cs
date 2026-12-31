using FluentServices.Services;

namespace FluentServices.Tests.Support;

/// <summary>
/// Services in memory, behaving like Windows as far as callers can tell: names compare without
/// regard to case, a request returns before it is carried out, Windows starts what a service needs
/// but refuses to stop one that others need, and it only answers a few questions about a service
/// that this user may not change (see <see cref="Protect"/>).
/// </summary>
public sealed class FakeServiceStore : IServiceStore
{
    private sealed class Entry
    {
        public required ServiceStatus Status { get; set; }
        public required ServiceConfiguration Configuration { get; set; }
        public RecoverySettings Recovery { get; set; } = new();

        /// <summary>What the next looks at the service find, one after the other. The last one stays.</summary>
        public Queue<ServiceStatus> ToCome { get; } = new();

        public Func<ServiceStatus, IEnumerable<ServiceStatus>>? OnStart { get; set; }
        public Func<ServiceStatus, IEnumerable<ServiceStatus>>? OnStop { get; set; }
        public ServiceAccess Refused { get; set; }
        public bool IsUnreadable { get; set; }
        public Dictionary<string, int> Fails { get; } = [];
    }

    private readonly Dictionary<string, Entry> _services = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _gate = new();
    private int _nextProcess = 1000;

    /// <summary>Every request that Windows passed on or carried out, in order, e.g. "Stop Spooler" or "SetStartup Spooler Disabled".</summary>
    public List<string> Calls { get; } = [];

    /// <summary>When set, listing the services fails with this error.</summary>
    public int? ListingFails { get; set; }

    /// <summary>How often all services were listed, and how often one of them was asked how it is set up.</summary>
    public int Listings { get; private set; }
    public int ConfigurationsRead { get; private set; }

    /// <summary>Called when all services are listed, on the thread that asks; block in it to make that slow.</summary>
    public Action? Listing { get; set; }

    public FakeServiceStore Add(string name, ServiceState state = ServiceState.Running, StartupType startup = StartupType.Automatic, string? displayName = null,
        string[]? dependsOn = null, bool hasTriggers = false, bool canStop = true, bool canPause = false, bool isPerUser = false, string account = "LocalSystem",
        string description = "", string? commandLine = null, bool isYetToStart = false)
    {
        lock (_gate)
        {
            var status = new ServiceStatus(name, displayName ?? name + " service", state) { IsPerUser = isPerUser, IsYetToStart = isYetToStart };
            _services[name] = new Entry
            {
                Status = Settled(status, state, canStop, canPause),
                Configuration = new ServiceConfiguration
                {
                    Startup = startup,
                    HasTriggers = hasTriggers,
                    Account = account,
                    Description = description,
                    CommandLine = commandLine ?? $@"C:\Services\{name}.exe",
                    DependsOn = dependsOn ?? []
                },
                OnStart = before => [Settled(before, ServiceState.Running, canStop, canPause)],
                OnStop = before => [Settled(before, ServiceState.Stopped, canStop, canPause)]
            };
        }
        return this;
    }

    public void Remove(string name)
    {
        lock (_gate) _services.Remove(name);
    }

    /// <summary>Windows does not let this user do <paramref name="access"/> to the service.</summary>
    public FakeServiceStore Protect(string name, ServiceAccess access = ServiceAccess.Start | ServiceAccess.Stop | ServiceAccess.PauseAndResume | ServiceAccess.Configure)
    {
        lock (_gate) _services[name].Refused = access;
        return this;
    }

    /// <summary>Windows does not even tell this user how the service is set up.</summary>
    public FakeServiceStore Hide(string name)
    {
        lock (_gate) _services[name].IsUnreadable = true;
        return this;
    }

    /// <summary>What the service does once it is asked to start: the looks at it find these one after the other, and the last from then on.</summary>
    public void OnStart(string name, params Func<ServiceStatus, ServiceStatus>[] steps)
    {
        lock (_gate) _services[name].OnStart = before => steps.Select(step => step(before));
    }

    public void OnStop(string name, params Func<ServiceStatus, ServiceStatus>[] steps)
    {
        lock (_gate) _services[name].OnStop = before => steps.Select(step => step(before));
    }

    /// <summary>Makes a request fail with an error, e.g. ("Start", 1069), or one of the questions "GetConfiguration" and "GetDependents".</summary>
    public void Fail(string name, string request, int code)
    {
        lock (_gate) _services[name].Fails[request] = code;
    }

    /// <summary>Puts the service into a state as if something outside of the app had done it.</summary>
    public void Set(string name, ServiceState state, int exitCode = 0)
    {
        lock (_gate)
        {
            Entry entry = _services[name];
            entry.ToCome.Clear();
            entry.Status = Settled(entry.Status, state, canStop: true, canPause: entry.Status.AcceptsPause) with { ExitCode = exitCode };
        }
    }

    public void Configure(string name, Func<ServiceConfiguration, ServiceConfiguration> change)
    {
        lock (_gate) _services[name].Configuration = change(_services[name].Configuration);
    }

    public ServiceState StateOf(string name)
    {
        lock (_gate) return _services[name].Status.State;
    }

    public ServiceConfiguration ConfigurationOf(string name)
    {
        lock (_gate) return _services[name].Configuration;
    }

    public RecoverySettings RecoveryOf(string name)
    {
        lock (_gate) return _services[name].Recovery;
    }

    public void SetRecoveryBefore(string name, RecoverySettings recovery)
    {
        lock (_gate) _services[name].Recovery = recovery;
    }

    public IReadOnlyList<ServiceStatus> GetStatuses()
    {
        Listing?.Invoke();
        lock (_gate)
        {
            Listings++;
            if (ListingFails is { } code) throw new ServiceException("", code);
            foreach (Entry entry in _services.Values) Advance(entry);
            return [.. _services.Values.Select(entry => entry.Status)];
        }
    }

    public ServiceStatus GetStatus(string service)
    {
        lock (_gate)
        {
            Entry entry = Find(service);
            Advance(entry);
            return entry.Status;
        }
    }

    public ServiceConfiguration GetConfiguration(string service)
    {
        lock (_gate)
        {
            ConfigurationsRead++;
            Entry entry = Request("GetConfiguration", service, 0);
            return entry.IsUnreadable ? ServiceConfiguration.Unreadable : entry.Configuration;
        }
    }

    public RecoverySettings GetRecovery(string service)
    {
        lock (_gate)
        {
            Entry entry = Find(service);
            return entry.IsUnreadable ? throw new ServiceException(service, ServiceErrors.AccessDenied) : entry.Recovery;
        }
    }

    public IReadOnlyList<ServiceStatus> GetDependents(string service, bool runningOnly)
    {
        lock (_gate)
        {
            // Whoever needs a dependent has to be stopped before it.
            var found = new List<ServiceStatus>();
            Collect(Request("GetDependents", service, 0).Status.Name);
            return [.. found.Where(dependent => !runningOnly || dependent.State != ServiceState.Stopped)];

            void Collect(string name)
            {
                foreach (Entry entry in _services.Values.Where(entry => entry.Configuration.DependsOn.Contains(name, StringComparer.OrdinalIgnoreCase)))
                {
                    if (found.Any(known => known.Name == entry.Status.Name)) continue;
                    Collect(entry.Status.Name);
                    if (found.All(known => known.Name != entry.Status.Name)) found.Add(entry.Status);
                }
            }
        }
    }

    public void RequireAccess(string service, ServiceAccess access)
    {
        lock (_gate)
        {
            if ((Find(service).Refused & access) != 0) throw new ServiceException(service, ServiceErrors.AccessDenied);
        }
    }

    public void Start(string service)
    {
        lock (_gate)
        {
            Entry entry = Request("Start", service, ServiceAccess.Start);
            if (entry.Status.State != ServiceState.Stopped) throw new ServiceException(service, ServiceErrors.AlreadyRunning);
            if (entry.Configuration.Startup == StartupType.Disabled) throw new ServiceException(service, ServiceErrors.Disabled);
            foreach (string needed in entry.Configuration.DependsOn.Where(name => _services.TryGetValue(name, out Entry? other) && other.Status.State == ServiceState.Stopped))
            {
                try
                {
                    Start(needed);
                    Advance(_services[needed]);
                }
                catch (ServiceException)
                {
                    throw new ServiceException(service, ServiceErrors.DependencyFailed);
                }
            }
            Calls.Add($"Start {entry.Status.Name}");
            Queue(entry, entry.OnStart!(entry.Status));
        }
    }

    public void Stop(string service)
    {
        lock (_gate)
        {
            Entry entry = Request("Stop", service, ServiceAccess.Stop);
            if (entry.Status.State == ServiceState.Stopped) throw new ServiceException(service, ServiceErrors.NotRunning);
            if (entry.Status.State.IsPending() || !entry.Status.AcceptsStop) throw new ServiceException(service, ServiceErrors.Busy);
            if (GetDependents(service, runningOnly: true).Count > 0) throw new ServiceException(service, ServiceErrors.NeededByOthers);
            Calls.Add($"Stop {entry.Status.Name}");
            Queue(entry, entry.OnStop!(entry.Status));
        }
    }

    public void Pause(string service)
    {
        lock (_gate)
        {
            Entry entry = Request("Pause", service, ServiceAccess.PauseAndResume);
            Calls.Add($"Pause {entry.Status.Name}");
            Queue(entry, [entry.Status with { State = ServiceState.Paused }]);
        }
    }

    public void Resume(string service)
    {
        lock (_gate)
        {
            Entry entry = Request("Resume", service, ServiceAccess.PauseAndResume);
            Calls.Add($"Resume {entry.Status.Name}");
            Queue(entry, [entry.Status with { State = ServiceState.Running }]);
        }
    }

    public void SetStartup(string service, StartupType startup)
    {
        lock (_gate)
        {
            Entry entry = Request("SetStartup", service, ServiceAccess.Configure);
            Calls.Add($"SetStartup {entry.Status.Name} {startup}");
            entry.Configuration = entry.Configuration with { Startup = startup };
        }
    }

    public void SetRecovery(string service, RecoverySettings recovery)
    {
        lock (_gate)
        {
            Entry entry = Request("SetRecovery", service, ServiceAccess.Configure);
            Calls.Add($"SetRecovery {entry.Status.Name}");
            entry.Recovery = recovery;
        }
    }

    private Entry Request(string request, string service, ServiceAccess access)
    {
        Entry entry = Find(service);
        if ((entry.Refused & access) != 0) throw new ServiceException(service, ServiceErrors.AccessDenied);
        if (entry.Fails.TryGetValue(request, out int code)) throw new ServiceException(service, code);
        return entry;
    }

    private Entry Find(string service) => _services.TryGetValue(service, out Entry? entry) ? entry : throw new ServiceException(service, ServiceErrors.NotFound);

    private static void Queue(Entry entry, IEnumerable<ServiceStatus> steps)
    {
        entry.ToCome.Clear();
        foreach (ServiceStatus step in steps) entry.ToCome.Enqueue(step);
    }

    private static void Advance(Entry entry)
    {
        if (entry.ToCome.TryDequeue(out ServiceStatus? next)) entry.Status = next;
    }

    private ServiceStatus Settled(ServiceStatus before, ServiceState state, bool canStop, bool canPause)
    {
        bool runs = state is ServiceState.Running or ServiceState.Paused;
        return before with
        {
            State = state,
            ProcessId = state == ServiceState.Stopped ? 0 : before.ProcessId > 0 ? before.ProcessId : ++_nextProcess,
            AcceptsStop = runs && canStop,
            AcceptsPause = runs && canPause,
            ExitCode = 0,
            Progress = 0
        };
    }
}

/// <summary>Programs without a computer: the file is what the command line says, and Microsoft made those below C:\Windows.</summary>
public sealed class FakeServicePrograms : IServicePrograms
{
    public ServiceProgram Find(string service, string commandLine) =>
        new(ProgramPath.Of(commandLine, _ => false), commandLine.StartsWith(@"C:\Windows\", StringComparison.OrdinalIgnoreCase) ? "Microsoft Corporation" : "Somebody else");
}

/// <summary>A user who answers when Windows asks for administrator rights, and an administrator to whom nothing is refused.</summary>
public sealed class FakeElevation : IElevation
{
    /// <summary>What the user says.</summary>
    public bool Consents { get; set; } = true;

    /// <summary>What the command ends with as administrator.</summary>
    public IReadOnlyList<ServiceFailure> Failures { get; set; } = [];

    /// <summary>Carries the command out, in place of a process with administrator rights.</summary>
    public Action<ServiceCommand>? Run { get; set; }

    public List<ServiceCommand> Asked { get; } = [];

    public Task<IReadOnlyList<ServiceFailure>?> RunAsync(ServiceCommand command)
    {
        Asked.Add(command);
        if (!Consents) return Task.FromResult<IReadOnlyList<ServiceFailure>?>(null);
        Run?.Invoke(command);
        return Task.FromResult<IReadOnlyList<ServiceFailure>?>(Failures);
    }
}

/// <summary>Records commands and answers them from a script.</summary>
public sealed class ScriptedCommands : IServiceCommands
{
    public List<ServiceCommand> Commands { get; } = [];
    public CommandOutcome Outcome { get; set; } = new([]);

    /// <summary>The services that a command is under way for.</summary>
    public HashSet<string> BusyWith { get; } = new(StringComparer.OrdinalIgnoreCase);

    public bool IsBusyWith(string service) => BusyWith.Contains(service);

    /// <summary>When set, a command is not carried out until the test completes this.</summary>
    public TaskCompletionSource? Hold { get; set; }

    public async Task<CommandOutcome> ExecuteAsync(ServiceCommand command)
    {
        Commands.Add(command);
        if (Hold is not null) await Hold.Task;
        return Outcome;
    }
}
