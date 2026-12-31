namespace FluentServices.Services;

/// <summary>What changed among the services since the last look at them.</summary>
/// <param name="Before">What <see cref="ServiceCatalog.Services"/> was.</param>
/// <param name="Now">What it is now. A service nothing changed about is the same instance in both.</param>
public sealed class ServicesChangedEventArgs(IReadOnlyDictionary<string, ServiceInfo> before, IReadOnlyDictionary<string, ServiceInfo> now) : EventArgs
{
    public IReadOnlyDictionary<string, ServiceInfo> Before { get; } = before;
    public IReadOnlyDictionary<string, ServiceInfo> Now { get; } = now;
}

/// <summary>
/// The services of this computer as the whole app sees them, kept up to date. It looks at what all
/// of them are doing every few seconds, which Windows answers in one go, so a service that anything
/// on the computer starts, stops, installs or removes shows up by itself. How a service is set up
/// takes several questions each and is only read while the service is new and when somebody asks for it
/// with <see cref="ReloadAsync"/>.
/// </summary>
public sealed class ServiceCatalog : IDisposable
{
    /// <summary>How long after one look the next one comes: while somebody can see the services, and while no window is open.</summary>
    internal static readonly TimeSpan WatchedPace = TimeSpan.FromSeconds(2), UnwatchedPace = TimeSpan.FromSeconds(10);

    private readonly IServiceStore _store;
    private readonly IServicePrograms _programs;
    private readonly ITimer _timer;

    // One look at a time. The snapshot is only replaced as a whole, by whoever holds this.
    private readonly SemaphoreSlim _looking = new(1, 1);
    private volatile IReadOnlyDictionary<string, ServiceInfo> _services = new Dictionary<string, ServiceInfo>(StringComparer.OrdinalIgnoreCase);
    private volatile string? _problem;

    // Services that were there for the first time at the last look. Only touched while looking.
    private HashSet<string> _new = new(StringComparer.OrdinalIgnoreCase);

    private volatile bool _isWatched = true;
    private volatile bool _started;
    private volatile bool _disposed;

    public ServiceCatalog(IServiceStore store, IServicePrograms programs, TimeProvider time)
    {
        _store = store;
        _programs = programs;
        _timer = time.CreateTimer(_ => _ = LookAgainAsync(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /// <summary>All services, by name. Empty until the first look at them is done.</summary>
    public IReadOnlyDictionary<string, ServiceInfo> Services => _services;

    /// <summary>Why the services could not be read the last time; null when they could. <see cref="Services"/> is then what they were before.</summary>
    public string? Problem => _problem;

    /// <summary>Raised on a pool thread after <see cref="Services"/> or <see cref="Problem"/> changed. Handlers are called one after the other and before the next look.</summary>
    public event EventHandler<ServicesChangedEventArgs>? Changed;

    /// <summary>Raised on a pool thread after every look that Windows answered, whether or not it found a change, and after <see cref="Changed"/>.</summary>
    public event EventHandler? Looked;

    /// <summary>How many services are asked how they are set up at the same time. The app opens its window meanwhile, so half of the processors are left to that.</summary>
    internal int SideBySide { get; init; } = Math.Clamp(Environment.ProcessorCount / 2, 1, 4);

    /// <summary>Whether a window shows the app. Without one the services are looked at less often.</summary>
    public bool IsWatched
    {
        get => _isWatched;
        set
        {
            if (_isWatched == value) return;
            _isWatched = value;
            // Whoever opens the window again wants to see how things are, not how they were ten seconds ago.
            if (value && _started) Plan(TimeSpan.Zero);
        }
    }

    /// <summary>Begins to look at the services, now and then again and again.</summary>
    public void Start()
    {
        _started = true;
        Plan(TimeSpan.Zero);
    }

    /// <summary>Reads everything about every service again, also how it is set up. Never throws, see <see cref="Problem"/>.</summary>
    public Task ReloadAsync() => ReadAsync(alsoConfiguration: true);

    /// <summary>Looks at what the services are doing right now, instead of waiting for the next look.</summary>
    public Task LookAsync() => ReadAsync(alsoConfiguration: false);

    private async Task LookAgainAsync()
    {
        try
        {
            await LookAsync();
        }
        catch (Exception ex)
        {
            // Nothing awaits this, and the next look may do better.
            Serilog.Log.Error(ex, "Looking at the services failed");
        }
        Plan(_isWatched ? WatchedPace : UnwatchedPace);
    }

    private void Plan(TimeSpan inTime)
    {
        if (!_disposed) _timer.Change(inTime, Timeout.InfiniteTimeSpan);
    }

    private async Task ReadAsync(bool alsoConfiguration)
    {
        await _looking.WaitAsync().ConfigureAwait(false);
        try
        {
            await Task.Run(() => Read(alsoConfiguration)).ConfigureAwait(false);
        }
        finally
        {
            _looking.Release();
        }
    }

    private void Read(bool alsoConfiguration)
    {
        IReadOnlyDictionary<string, ServiceInfo> before = _services;
        IReadOnlyDictionary<string, ServiceInfo> now;
        try
        {
            now = Compare(before, _store.GetStatuses(), alsoConfiguration);
        }
        catch (ServiceException ex)
        {
            // Said once: this comes back every few seconds for as long as the trouble lasts.
            if (_problem == ex.Message) return;
            Serilog.Log.Error(ex, "The services could not be read");
            _problem = ex.Message;
            Tell(Changed, new ServicesChangedEventArgs(before, before));
            return;
        }

        bool recovered = _problem is not null;
        _problem = null;
        _services = now;
        if (!ReferenceEquals(before, now) || recovered) Tell(Changed, new ServicesChangedEventArgs(before, now));
        Tell(Looked, EventArgs.Empty);
    }

    private IReadOnlyDictionary<string, ServiceInfo> Compare(IReadOnlyDictionary<string, ServiceInfo> before, IReadOnlyList<ServiceStatus> statuses, bool alsoConfiguration)
    {
        var now = new Dictionary<string, ServiceInfo>(statuses.Count, StringComparer.OrdinalIgnoreCase);
        bool changed = statuses.Count != before.Count;

        // An installer makes a service first and says more about it a moment later: what it is for, or
        // that it is to start delayed. So how a new one is set up is read once more at the next look.
        HashSet<string> readAgain = _new;
        _new = new HashSet<string>(before.Count == 0 ? [] : statuses.Select(status => status.Name).Where(name => !before.ContainsKey(name)), StringComparer.OrdinalIgnoreCase);
        Dictionary<string, ServiceInfo> read = ReadInFull([.. statuses.Where(status =>
            alsoConfiguration || !before.ContainsKey(status.Name) || readAgain.Contains(status.Name))]);
        foreach (ServiceStatus status in statuses)
        {
            ServiceInfo? known = before.GetValueOrDefault(status.Name);
            if (read.TryGetValue(status.Name, out ServiceInfo? info))
            {
                if (info == known) info = known;
            }
            else
            {
                info = known!.Status == status ? known : known with { Status = status };
            }
            changed |= !ReferenceEquals(info, known);
            now[status.Name] = info;
        }
        return changed ? now : before;
    }

    // How one service is set up takes a dozen questions to Windows, and most of that time the app
    // waits for the answer. The first list shows only once all services have been asked.
    private Dictionary<string, ServiceInfo> ReadInFull(ServiceStatus[] statuses)
    {
        var infos = new ServiceInfo[statuses.Length];
        Parallel.For(0, statuses.Length, new ParallelOptions { MaxDegreeOfParallelism = SideBySide }, i =>
        {
            ServiceConfiguration configuration = ConfigurationOf(statuses[i].Name);
            infos[i] = new ServiceInfo(statuses[i], configuration, _programs.Find(statuses[i].Name, configuration.CommandLine));
        });

        var read = new Dictionary<string, ServiceInfo>(infos.Length, StringComparer.OrdinalIgnoreCase);
        foreach (ServiceInfo info in infos) read[info.Name] = info;
        return read;
    }

    private ServiceConfiguration ConfigurationOf(string service)
    {
        try
        {
            return _store.GetConfiguration(service);
        }
        catch (ServiceException ex)
        {
            // Removed a moment ago, and gone from the next look, or in a state Windows finds no words for.
            Serilog.Log.Debug(ex, "How the service {Service} is set up could not be read", service);
            return ServiceConfiguration.Unreadable;
        }
    }

    private void Tell(Delegate? listeners, EventArgs news)
    {
        if (_disposed) return;
        foreach (Delegate listener in listeners?.GetInvocationList() ?? [])
        {
            try
            {
                if (listener is EventHandler<ServicesChangedEventArgs> changed) changed(this, (ServicesChangedEventArgs)news);
                else ((EventHandler)listener)(this, news);
            }
            catch (Exception ex)
            {
                // One listener in trouble must not keep the news from the others, nor stop the looking.
                Serilog.Log.Error(ex, "A change of the services could not be passed on");
            }
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _timer.Dispose();
    }
}
