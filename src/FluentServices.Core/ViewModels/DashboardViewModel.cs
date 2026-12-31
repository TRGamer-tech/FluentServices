using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FluentServices.History;
using FluentServices.Localization;
using FluentServices.Services;

namespace FluentServices.ViewModels;

/// <summary>Narrows the dashboard's log. The order is that of the filter's entries.</summary>
public enum LogFilter
{
    All,
    Problems,
    Changes
}

/// <summary>A service in one of the dashboard's lists.</summary>
/// <param name="ShouldBeRunning">It is stopped, although it starts with Windows.</param>
/// <param name="Text">What there is to say about it in that list.</param>
public sealed record ServiceLine(string Name, string DisplayName, ServiceState State, bool ShouldBeRunning, string Text)
{
    /// <summary>What a screen reader announces for the line.</summary>
    public override string ToString() => $"{DisplayName}, {Text}";
}

/// <summary>An entry of the dashboard's log.</summary>
/// <param name="Name">The service to go to for more; null when it is not on this computer any more.</param>
/// <param name="Event">Tells entries apart that read the same.</param>
public sealed record LogEntry(ServiceEvent Event, string? Name, string DisplayName, string Label, string Detail, string Time)
{
    public ServiceEventKind Kind => Event.Kind;

    public override string ToString() => string.Join(", ", new[] { DisplayName, Label, Detail, Time }.Where(text => text.Length > 0));
}

/// <summary>
/// The dashboard of one window: how the services are doing, and what the event log had to say about
/// them over the last seven days.
/// </summary>
/// <remarks>
/// The services come from the <see cref="ServiceCatalog"/>, so the figures keep themselves up to
/// date. The event log is read when the page comes on screen, and the newest part of it again
/// whenever services changed.
/// </remarks>
public sealed partial class DashboardViewModel : ObservableObject, IDisposable
{
    internal static readonly TimeSpan Period = TimeSpan.FromDays(7);

    /// <summary>Windows writes an event a moment after the service changed, and changes come in groups.</summary>
    internal static readonly TimeSpan RefreshDelay = TimeSpan.FromSeconds(1);

    /// <summary>How many entries the log shows, and how many of the period are read at most.</summary>
    internal const int MostShown = 50, MostRead = 5000;

    private readonly ServiceCatalog _catalog;
    private readonly PinnedServices _pinned;
    private readonly IServiceHistory _history;
    private readonly IShellNavigator _navigator;
    private readonly IUiThread _ui;
    private readonly TimeProvider _time;
    private readonly ITimer _refreshTimer;
    private readonly ReadQueue _reads = new();
    private readonly CancellationTokenSource _closing = new();

    // The events of the period, newest first. Null until they could be read for the first time.
    private IReadOnlyList<ServiceEvent>? _events;
    private bool _isShown, _refreshPlanned;

    public DashboardViewModel(ServiceCatalog catalog, PinnedServices pinned, IServiceHistory history, IShellNavigator navigator, IUiThread ui, TimeProvider time)
    {
        _catalog = catalog;
        _pinned = pinned;
        _history = history;
        _navigator = navigator;
        _ui = ui;
        _time = time;
        _refreshTimer = time.CreateTimer(_ => ui.Post(Refresh), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _catalog.Changed += OnServicesChanged;
        _pinned.Changed += OnPinnedChanged;
    }

    /// <summary>False until the services have been read; zeros are not shown in their place.</summary>
    [ObservableProperty] private bool _hasFigures;

    /// <summary>True while the event log is being read.</summary>
    [ObservableProperty] private bool _isLoading;

    [ObservableProperty] private int _total;
    [ObservableProperty] private string _totalNote = "";
    [ObservableProperty] private int _notRunningCount;
    [ObservableProperty] private string _pinnedText = "";
    [ObservableProperty] private string _pinnedNote = "";
    [ObservableProperty] private string _problemText = "";
    [ObservableProperty] private string _problemNote = "";

    /// <summary>Why the services or the event log could not be read.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProblem))]
    private string? _problem;

    public bool HasProblem => Problem is not null;

    /// <summary>Which entries the log shows.</summary>
    [ObservableProperty] private LogFilter _filter;

    // Kept up to date entry by entry: a list control then keeps its scroll position, focus and tooltips.
    public ObservableCollection<ServiceLine> Pinned { get; } = [];
    public ObservableCollection<ServiceLine> NotRunning { get; } = [];
    public ObservableCollection<LogEntry> Log { get; } = [];

    public bool NothingPinned => Pinned.Count == 0;
    public bool AllRunning => NotRunning.Count == 0;

    /// <summary>Windows recorded nothing, which nobody knows before the log could be read.</summary>
    public bool LogIsEmpty => Log.Count == 0 && _events is not null && HistoryProblem is null;

    partial void OnFilterChanged(LogFilter value) => Present();

    /// <summary>Leads to a service of one of the lists.</summary>
    public void ShowService(string? name)
    {
        if (name is not null) _navigator.ShowService(name);
    }

    /// <summary>Tells the dashboard that its page came on screen.</summary>
    public Task ShowAsync()
    {
        _isShown = true;
        Present();
        return ReadEventsAsync();
    }

    /// <summary>Tells the dashboard that its page left the screen.</summary>
    public void Hide() => _isShown = false;

    /// <summary>Reads the services and the event log anew.</summary>
    [RelayCommand]
    public async Task LoadAsync()
    {
        await Task.WhenAll(_catalog.ReloadAsync(), ReadEventsAsync(anew: true));
        Present();
    }

    public void Dispose()
    {
        _catalog.Changed -= OnServicesChanged;
        _pinned.Changed -= OnPinnedChanged;
        _refreshTimer.Dispose();
        _closing.Cancel();
    }

    // Both report on whatever thread they noticed on, and what was posted before the window closed can still arrive after it.
    private void OnServicesChanged(object? sender, ServicesChangedEventArgs change) => _ui.Post(() =>
    {
        if (_closing.IsCancellationRequested || !_isShown) return;
        Present();
        if (_refreshPlanned) return;
        _refreshPlanned = true;
        _refreshTimer.Change(RefreshDelay, Timeout.InfiniteTimeSpan);
    });

    private void OnPinnedChanged(object? sender, EventArgs e) => _ui.Post(() =>
    {
        if (!_closing.IsCancellationRequested && _isShown) Present();
    });

    private void Refresh()
    {
        _refreshPlanned = false;
        if (!_closing.IsCancellationRequested && _isShown) PendingRefresh = ReadEventsAsync();
    }

    /// <summary>The read that the last change of a service set off. Tests wait on this instead of on the clock.</summary>
    internal Task PendingRefresh { get; private set; } = Task.CompletedTask;

    /// <summary>Reads the events since the newest one it has. If it has none, or is to begin <paramref name="anew"/>, those of the whole period. Never throws.</summary>
    private Task ReadEventsAsync(bool anew = false) => _reads.Enqueue(async () =>
    {
        // The times in the log are those of the time zone Windows uses now. .NET keeps the zone it
        // read first until its cache is cleared.
        TimeZoneInfo.ClearCachedData();

        DateTimeOffset start = _time.GetUtcNow() - Period;
        // What it has stays on screen until the read is done.
        IReadOnlyList<ServiceEvent> had = anew ? [] : _events ?? [];
        IsLoading = had.Count == 0;
        try
        {
            DateTimeOffset since = had.Count > 0 && had[0].Time > start ? had[0].Time : start;
            IReadOnlyList<ServiceEvent> read = await Task.Run(() => _history.GetEvents(MostRead, since, service: null, _closing.Token), _closing.Token);

            // The newest event it had is read once more, as others may have been written in the same moment.
            var known = had.ToHashSet();
            _events = [.. read.Where(e => !known.Contains(e)).Concat(had).Where(e => e.Time >= start).Take(MostRead)];
            HistoryProblem = null;
        }
        catch (OperationCanceledException)
        {
            return; // The window closed.
        }
        catch (HistoryUnavailableException ex)
        {
            HistoryProblem = Loc.Format("Details.History.Unavailable", ex.InnerException?.Message ?? ex.Message);
        }
        finally
        {
            IsLoading = false;
        }
        Present();
    });

    private string? HistoryProblem { get; set; }

    /// <summary>Works out what the dashboard shows from what it has.</summary>
    private void Present()
    {
        IReadOnlyDictionary<string, ServiceInfo> services = _catalog.Services;
        Problem = _catalog.Problem ?? HistoryProblem;
        HasFigures = services.Count > 0;

        int running = services.Values.Count(service => service.State == ServiceState.Running);
        Total = services.Count;
        TotalNote = Loc.Format("Dashboard.Total.NoteFormat", running, services.Count - running);

        List<ServiceInfo> notRunning = [.. services.Values.Where(service => service.ShouldBeRunning).OrderBy(service => service.DisplayName, StringComparer.CurrentCultureIgnoreCase)];
        NotRunningCount = notRunning.Count;
        NotRunning.SyncWith([.. notRunning.Select(service => LineOf(service, ServiceText.LastError(service.Status) is { Length: > 0 } error ? error : ServiceText.Startup(service.Configuration)))]);

        IReadOnlyList<ServiceInfo> pinned = _pinned.Services;
        int pinnedRunning = pinned.Count(service => service.State == ServiceState.Running);
        PinnedText = pinned.Count == 0 ? "-" : Loc.Format("Dashboard.Pinned.ValueFormat", pinnedRunning, pinned.Count);
        PinnedNote = Loc.Get(pinned.Count == 0 ? "Dashboard.Pinned.None" : pinnedRunning == pinned.Count ? "Dashboard.Pinned.AllRunning" : "Dashboard.Pinned.SomeStopped");
        Pinned.SyncWith([.. pinned.Select(service => LineOf(service, ServiceText.State(service.State)))]);

        IReadOnlyList<ServiceEvent> events = _events ?? [];
        List<ServiceEvent> problems = [.. events.Where(e => e.IsProblem)];
        int failing = problems.Select(e => e.Name.Length > 0 ? e.Name : e.Service).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        ProblemText = _events is null ? "-" : problems.Count.ToString(CultureInfo.CurrentCulture);
        ProblemNote = _events is null ? "" : Loc.Format("Dashboard.Problems.NoteFormat", failing);

        ILookup<string, ServiceInfo> byDisplayName = services.Values.ToLookup(service => service.DisplayName, StringComparer.OrdinalIgnoreCase);
        Log.SyncWith([.. events.Where(Passes).Take(MostShown).Select(e => EntryOf(e, services, byDisplayName))]);

        OnPropertyChanged(nameof(NothingPinned));
        OnPropertyChanged(nameof(AllRunning));
        OnPropertyChanged(nameof(LogIsEmpty));
    }

    private bool Passes(ServiceEvent e) => Filter switch
    {
        LogFilter.Problems => e.IsProblem,
        LogFilter.Changes => !e.IsProblem,
        _ => true
    };

    private static ServiceLine LineOf(ServiceInfo service, string text) => new(service.Name, service.DisplayName, service.State, service.ShouldBeRunning, text);

    private LogEntry EntryOf(ServiceEvent e, IReadOnlyDictionary<string, ServiceInfo> services, ILookup<string, ServiceInfo> byDisplayName)
    {
        ServiceInfo? service = services.GetValueOrDefault(e.Name.Length > 0 ? e.Name : e.Service) ?? byDisplayName[e.Service].FirstOrDefault();
        return new LogEntry(e, service?.Name, service?.DisplayName ?? e.Service, HistoryText.Label(e), HistoryText.Detail(e),
            TimeZoneInfo.ConvertTime(e.Time, _time.LocalTimeZone).ToString("g", CultureInfo.CurrentCulture));
    }
}
