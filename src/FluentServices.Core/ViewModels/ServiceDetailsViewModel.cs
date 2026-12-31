using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FluentServices.History;
using FluentServices.Localization;
using FluentServices.Services;

namespace FluentServices.ViewModels;

/// <summary>How far back the history of a service is shown.</summary>
public enum HistoryPeriod
{
    Today,
    LastSevenDays,
    LastThirtyDays,
    Everything
}

/// <summary>One event of a service's history, worded for the list.</summary>
public sealed record HistoryEntry(ServiceEvent Event, string Time, string Label, string Details)
{
    public bool IsProblem => Event.IsProblem;

    /// <summary>What the row shows: this is what a screen reader announces for it, not the record with all it holds.</summary>
    public override string ToString() => Details.Length > 0 ? $"{Time}, {Label}, {Details}" : $"{Time}, {Label}";
}

public sealed class ServiceDetailsFactory(IServiceStore store, ServiceCatalog catalog, IServiceHistory history, IFilePicker files, IClipboard clipboard, TimeProvider time)
{
    public ServiceDetailsViewModel Create(ServiceRow service) => new(service, store, catalog, history, files, clipboard, time);
}

/// <summary>
/// What the app knows about one service beyond its row: what it needs, what needs it, and what
/// became of it. Dispose of it when the details close.
/// </summary>
public sealed partial class ServiceDetailsViewModel : ObservableObject, IDisposable
{
    /// <summary>The newest events of the chosen period; more would only slow the list down.</summary>
    internal const int MostEvents = 500;

    private readonly IServiceStore _store;
    private readonly ServiceCatalog _catalog;
    private readonly IServiceHistory _history;
    private readonly IFilePicker _files;
    private readonly IClipboard _clipboard;
    private readonly TimeProvider _time;
    private CancellationTokenSource? _loading;

    // Whether the last read of the history failed.
    private bool _isUnknown;

    internal ServiceDetailsViewModel(ServiceRow service, IServiceStore store, ServiceCatalog catalog, IServiceHistory history, IFilePicker files,
        IClipboard clipboard, TimeProvider time)
    {
        Row = service;
        _store = store;
        _catalog = catalog;
        _history = history;
        _files = files;
        _clipboard = clipboard;
        _time = time;
        DependsOn = [.. service.Info.Configuration.DependsOn.Select(Describe)];
    }

    /// <summary>The service. It stays up to date while the details are open.</summary>
    public ServiceRow Row { get; }

    public string ProgramFile => Row.Info.Program.File;
    public string Company => Row.Info.Program.Company;

    /// <summary>What Windows starts for the service. Empty when that is the program and nothing more, as the program is shown already.</summary>
    public string CommandLine
    {
        get
        {
            string command = Row.Info.Configuration.CommandLine;
            return command.Trim().Trim('"').Equals(ProgramFile, StringComparison.OrdinalIgnoreCase) ? "" : command;
        }
    }

    /// <summary>The services that have to run before this one can, one line each.</summary>
    public IReadOnlyList<string> DependsOn { get; }

    /// <summary>The services that cannot run without this one, one line each. Empty until loaded.</summary>
    [ObservableProperty] private IReadOnlyList<string> _neededBy = [];

    /// <summary>The events of the chosen period, newest first.</summary>
    public ObservableCollection<HistoryEntry> Entries { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsNoHistory))]
    private bool _isLoading;

    /// <summary>Index into <see cref="HistoryPeriod"/>; changing it reads the history anew.</summary>
    [ObservableProperty] private int _periodIndex = (int)HistoryPeriod.LastThirtyDays;

    /// <summary>Why the history could not be read, exported or copied, in the user's language.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProblem))]
    private string? _problem;

    public bool HasProblem => Problem is not null;

    /// <summary>Nothing was recorded. After a read that failed, nobody knows that.</summary>
    public bool ShowsNoHistory => !IsLoading && !_isUnknown && Entries.Count == 0;

    /// <summary>Reads what the row does not have. Call once when the details open.</summary>
    public async Task LoadAsync()
    {
        Task neededBy = LoadNeededByAsync();
        await LoadHistoryAsync();
        await neededBy;
    }

    private async Task LoadNeededByAsync()
    {
        try
        {
            IReadOnlyList<ServiceStatus> dependents = await Task.Run(() => _store.GetDependents(Row.Name, runningOnly: false));
            NeededBy = [.. dependents.OrderBy(service => service.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                .Select(service => Loc.Format("Text.DetailFormat", service.DisplayName, ServiceText.State(service.State)))];
        }
        catch (ServiceException ex)
        {
            // A few services keep it to themselves. The rest of the details is worth showing all the same.
            Serilog.Log.Information(ex, "The services that depend on {Service} could not be read", Row.Name);
        }
    }

    // A service can name one that is not installed.
    private string Describe(string name) =>
        _catalog.Services.TryGetValue(name, out ServiceInfo? service)
            ? Loc.Format("Text.DetailFormat", service.DisplayName, ServiceText.State(service.State))
            : name;

    partial void OnPeriodIndexChanged(int oldValue, int newValue)
    {
        // A list control reports -1 while its items are being replaced. The period stays then, and so does what is listed.
        if (newValue < 0 || newValue > (int)HistoryPeriod.Everything) PeriodIndex = oldValue;
        else if (oldValue >= 0) _ = LoadHistoryAsync();
    }

    [RelayCommand]
    public async Task LoadHistoryAsync()
    {
        // The user's days and times are those of the time zone Windows uses now. .NET keeps the
        // zone it read first until its cache is cleared.
        TimeZoneInfo.ClearCachedData();

        _loading?.Cancel();
        var loading = _loading = new CancellationTokenSource();
        IsLoading = true;
        Problem = null;
        try
        {
            DateTimeOffset? since = Since((HistoryPeriod)PeriodIndex);
            IReadOnlyList<ServiceEvent> events = await Task.Run(() => _history.GetEvents(MostEvents, since, Row.Info, loading.Token), loading.Token);
            if (loading.IsCancellationRequested) return;
            _isUnknown = false;
            Present(events);
        }
        catch (OperationCanceledException)
        {
            // A newer request is on its way, or the details were closed.
        }
        catch (HistoryUnavailableException ex)
        {
            _isUnknown = true;
            Present([]);
            Problem = Loc.Format("Details.History.Unavailable", ex.InnerException?.Message ?? ex.Message);
        }
        finally
        {
            if (_loading == loading) IsLoading = false;
        }
    }

    private void Present(IReadOnlyList<ServiceEvent> events)
    {
        Entries.Clear();
        foreach (ServiceEvent e in events)
        {
            string time = TimeZoneInfo.ConvertTime(e.Time, _time.LocalTimeZone).ToString("G", CultureInfo.CurrentCulture);
            Entries.Add(new HistoryEntry(e, time, HistoryText.Label(e), HistoryText.Detail(e)));
        }
        OnPropertyChanged(nameof(ShowsNoHistory));
    }

    // Days are the user's days: they begin at local midnight.
    private DateTimeOffset? Since(HistoryPeriod period)
    {
        DateTime today = _time.GetLocalNow().Date;
        return period switch
        {
            HistoryPeriod.Today => Midnight(today),
            HistoryPeriod.LastSevenDays => Midnight(today.AddDays(-6)),
            HistoryPeriod.LastThirtyDays => Midnight(today.AddDays(-29)),
            _ => null
        };

        // On a day daylight saving time begins or ends, midnight has another offset than the rest of the day.
        DateTimeOffset Midnight(DateTime day) => new(day, _time.LocalTimeZone.GetUtcOffset(day));
    }

    /// <summary>Saves the events that are listed as a CSV file the user chooses.</summary>
    [RelayCommand]
    private async Task ExportCsvAsync()
    {
        if (await _files.PickSaveFileAsync(Loc.Get("Details.History.ExportTitle"), "CSV", "csv", Row.Name + "_history") is not { } file) return;
        try
        {
            await File.WriteAllBytesAsync(file, HistoryText.ToCsv(Entries.Select(entry => entry.Event), Row.Name, _time.LocalTimeZone));
            ForgetProblem();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Problem = Loc.Format("File.WriteFailedFormat", ex.Message);
        }
    }

    /// <summary>Puts the listed events on the clipboard, one line each, columns separated by tabs. Without any, the clipboard keeps what it has.</summary>
    [RelayCommand]
    private void Copy()
    {
        if (Entries.Count == 0) return;
        if (!_clipboard.SetText(string.Join(Environment.NewLine, Entries.Select(entry => $"{entry.Time}\t{entry.Label}\t{entry.Details}"))))
            Problem = Loc.Get("Clipboard.Busy");
        else
            ForgetProblem();
    }

    // What could not be saved or copied before has worked now. That the log could not be read is still so.
    private void ForgetProblem()
    {
        if (!_isUnknown) Problem = null;
    }

    public void Dispose() => _loading?.Cancel();
}
