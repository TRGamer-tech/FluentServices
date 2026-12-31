using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FluentServices.Localization;
using FluentServices.Services;
using FluentServices.Settings;

namespace FluentServices.ViewModels;

/// <summary>What the list is ordered by.</summary>
public enum ServiceSort
{
    Name,
    State,
    Startup,
    Account
}

/// <summary>Narrows the list by what the services are doing. The order is that of the filter's list.</summary>
public enum ServiceStateFilter
{
    All,
    Running,
    Stopped,
    Paused
}

/// <summary>Narrows the list by when Windows starts the services. The order is that of the filter's list.</summary>
public enum ServiceStartupFilter
{
    All,
    Automatic,
    Manual,
    Disabled
}

/// <summary>
/// The list of services of one window: which of them are shown and in what order, what is
/// selected, and everything that can be done to services from the list. What there is to show comes
/// from the <see cref="ServiceCatalog"/>, so the list keeps itself up to date.
/// </summary>
public sealed partial class ServicesViewModel : ObservableObject, IDisposable
{
    /// <summary>How many services a question names before it only counts the rest.</summary>
    private const int MostNamed = 8;

    private readonly ServiceCatalog _catalog;
    private readonly IServiceStore _store;
    private readonly IServiceCommands _commands;
    private readonly PinnedServices _pinned;
    private readonly ISettingsStore _settings;
    private readonly IPrompts _prompts;
    private readonly IFilePicker _files;
    private readonly IClipboard _clipboard;
    private readonly IAppLifetime _app;
    private readonly IUiThread _ui;

    // Every service, by name. A row is brought up to date in place, so selection and scroll position survive.
    private readonly Dictionary<string, ServiceRow> _all = new(StringComparer.OrdinalIgnoreCase);

    // The snapshot the rows were last brought in line with.
    private IReadOnlyDictionary<string, ServiceInfo>? _shown;

    private IReadOnlyList<ServiceRow> _selection = [];
    private int _reloads;
    private bool _disposed;

    public ServicesViewModel(ServiceCatalog catalog, IServiceStore store, IServiceCommands commands, PinnedServices pinned, ISettingsStore settings,
        IPrompts prompts, IFilePicker files, IClipboard clipboard, IAppLifetime app, IUiThread ui)
    {
        _catalog = catalog;
        _store = store;
        _commands = commands;
        _pinned = pinned;
        _settings = settings;
        _prompts = prompts;
        _files = files;
        _clipboard = clipboard;
        _app = app;
        _ui = ui;
        _view = settings.Current.LastView;
        _catalog.Changed += OnServicesChanged;
        _settings.Changed += OnSettingsChanged;
        Show();
    }

    /// <summary>The services to show, in the order to show them.</summary>
    public ObservableCollection<ServiceRow> Services { get; } = [];

    /// <summary>The control that shows <see cref="Services"/>, for as long as there is one.</summary>
    public IListControl? ListControl { get; set; }

    /// <summary>True until the services have been read for the first time, and while the user has them read again.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsNothing))]
    private bool _isLoading;

    /// <summary>Why the services could not be read the last time, if they could not.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLoadError), nameof(EmptyText))]
    private string? _loadError;

    public bool HasLoadError => LoadError is not null;

    /// <summary>There are services, but none that what the user chose would show.</summary>
    public bool ShowsNothing => Services.Count == 0 && !IsLoading;

    /// <summary>
    /// What to say in place of an empty list. Without pinned services that is how to pin one, and without
    /// any that should be running that all is well: only when there are none, not when the search or a filter hides them.
    /// </summary>
    public string EmptyText => Loc.Get(HasLoadError || _all.Values.Any(IsInView) ? "Services.Empty.Filtered" : View switch
    {
        ServiceView.Pinned => "Services.Empty.Pinned",
        ServiceView.NotRunning => "Services.Empty.NotRunning",
        _ => "Services.Empty.Filtered"
    });

    [ObservableProperty] private string _searchText = "";

    /// <summary>Position of the selected <see cref="ServiceStateFilter"/> in the filter's list.</summary>
    [ObservableProperty] private int _stateFilterIndex;

    /// <summary>Position of the selected <see cref="ServiceStartupFilter"/> in the filter's list.</summary>
    [ObservableProperty] private int _startupFilterIndex;

    /// <summary>Which services the list is about: all, or some of them. The next start of the app begins with it.</summary>
    [ObservableProperty] private ServiceView _view;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SortText), nameof(SortDescription))]
    private ServiceSort _sort;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SortText), nameof(SortDescription))]
    private bool _sortAscending = true;

    /// <summary>The caption of the sort button: what the list is sorted by.</summary>
    public string SortText => Loc.Format("Main.Toolbar.SortActiveFormat", SortAscending ? "▲" : "▼", Loc.Get("Main.Sort." + Sort));

    /// <summary>The same in words, for the tooltip and screen readers, which read the arrow of the caption as a symbol's name.</summary>
    public string SortDescription =>
        Loc.Format("Main.Toolbar.SortedByFormat", Loc.Get("Main.Sort." + Sort), Loc.Get(SortAscending ? "Main.Sort.Ascending" : "Main.Sort.Descending"));

    /// <summary>How many services the list shows, and of how many if it does not show all.</summary>
    public string CountText => Services.Count == _all.Count
        ? Loc.Format("Services.CountFormat", _all.Count)
        : Loc.Format("Services.CountOfFormat", Services.Count, _all.Count);

    /// <summary>False when Windows asks for administrator rights for nearly every change.</summary>
    public bool IsElevated => _app.IsElevated;

    /// <summary>The service that commands for a single service apply to: the only selected one.</summary>
    public ServiceRow? SelectedService => _selection.Count == 1 ? _selection[0] : null;

    public bool HasSelection => _selection.Count > 0;
    public bool HasSeveralSelected => _selection.Count > 1;
    public string SelectionText => Loc.Format("Main.Batch.SelectedCountFormat", _selection.Count);

    /// <summary>What <see cref="TogglePinCommand"/> does to the selected services: the pins come off once all of them have one.</summary>
    public string PinText => Loc.Get(HasSelection && _selection.All(row => row.IsPinned) ? "Service.Unpin" : "Service.Pin");

    partial void OnSearchTextChanged(string value) => Refilter();
    partial void OnStateFilterIndexChanged(int value) => Refilter();
    partial void OnStartupFilterIndexChanged(int value) => Refilter();
    partial void OnSortChanged(ServiceSort value) => Refilter();
    partial void OnSortAscendingChanged(bool value) => Refilter();

    partial void OnViewChanged(ServiceView value)
    {
        _settings.Update(settings => settings with { LastView = value });
        Refilter();
    }

    /// <summary>Tells the view model what the list control has selected.</summary>
    public void Select(IReadOnlyList<ServiceRow> rows)
    {
        foreach (ServiceRow row in _selection.Except(rows)) row.IsSelected = false;
        foreach (ServiceRow row in rows) row.IsSelected = true;
        _selection = rows;

        OnPropertyChanged(nameof(SelectedService));
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(HasSeveralSelected));
        OnPropertyChanged(nameof(SelectionText));
        OnPropertyChanged(nameof(PinText));
    }

    /// <summary>The row of the service of that name, if there is one.</summary>
    public ServiceRow? Find(string name) => _all.GetValueOrDefault(name);

    /// <summary>Lets go of every filter that keeps the service from being shown.</summary>
    /// <returns>Its row; null when there is no such service.</returns>
    public ServiceRow? Reveal(string name)
    {
        if (Find(name) is not { } row) return null;
        if (Services.Contains(row)) return row;

        SearchText = "";
        StateFilterIndex = 0;
        StartupFilterIndex = 0;
        if (!Services.Contains(row)) View = ServiceView.All;
        return row;
    }

    /// <summary>Sorts by <paramref name="by"/>; choosing the current order again reverses it.</summary>
    [RelayCommand]
    private void SortBy(ServiceSort by)
    {
        if (by == Sort) SortAscending = !SortAscending;
        else (Sort, SortAscending) = (by, true);
    }

    /// <summary>Reads everything about the services again, also what another program may have changed about their set-up.</summary>
    [RelayCommand]
    public async Task ReloadAsync()
    {
        _reloads++;
        IsLoading = true;
        try
        {
            await _catalog.ReloadAsync();
            Show();
        }
        finally
        {
            IsLoading = --_reloads > 0 || _shown is not { Count: > 0 } && LoadError is null;
        }
    }

    // Each takes the given service, or without one all that are selected, and of those the ones it
    // makes sense for. One command does not wait for another: some services take minutes to stop.

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task StartAsync(ServiceRow? row) => RunAsync(ServiceVerb.Start, Targets(row, target => target.CanStart));

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task StopAsync(ServiceRow? row) => RunAsync(ServiceVerb.Stop, Targets(row, target => target.CanStop));

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task RestartAsync(ServiceRow? row) => RunAsync(ServiceVerb.Restart, Targets(row, target => target.CanRestart));

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task PauseAsync(ServiceRow? row) => RunAsync(ServiceVerb.Pause, Targets(row, target => target.CanPause));

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task ResumeAsync(ServiceRow? row) => RunAsync(ServiceVerb.Resume, Targets(row, target => target.CanResume));

    /// <summary>Changes the startup type of <paramref name="row"/>, or without one of every selected service.</summary>
    public async Task SetStartupAsync(ServiceRow? row, StartupType startup)
    {
        List<ServiceRow> rows = Targets(row, target => !target.IsBusy && target.Info.Startup != startup);
        if (rows.Count == 0) return;

        if (startup == StartupType.Disabled && _settings.Current.ConfirmStop)
        {
            string question = rows.Count == 1
                ? Loc.Format("Dialog.Disable.OneFormat", rows[0].DisplayName)
                : Loc.Format("Dialog.Disable.SeveralFormat", rows.Count);
            if (!await _prompts.ConfirmAsync(Loc.Get("Dialog.Disable.Title"), question, Loc.Get("Dialog.Disable.Confirm"))) return;
        }
        await ExecuteAsync(new ServiceCommand(ServiceVerb.Configure, NamesOf(rows)) { Startup = startup }, rows);
    }

    /// <summary>Pins the selected services, or takes the pin off them if all of them have one.</summary>
    [RelayCommand]
    private void TogglePin(ServiceRow? row)
    {
        List<ServiceRow> rows = Targets(row, _ => true);
        bool pin = rows.Any(target => !target.IsPinned);
        foreach (ServiceRow target in rows) _pinned.SetPinned(target.Info, pin);
    }

    [RelayCommand]
    private async Task CopyNameAsync(ServiceRow? row)
    {
        List<ServiceRow> rows = Targets(row, _ => true);
        if (rows.Count > 0 && !_clipboard.SetText(string.Join(Environment.NewLine, NamesOf(rows)))) await _prompts.ShowErrorAsync(Loc.Get("Clipboard.Busy"));
    }

    /// <summary>
    /// Loads how a service is set up into an editor; null if that cannot be read, which the user
    /// is told.
    /// </summary>
    public async Task<ServiceEditorViewModel?> EditAsync(ServiceRow row)
    {
        try
        {
            (StartupType startup, RecoverySettings recovery) = await Task.Run(() => (_store.GetConfiguration(row.Name).Startup, _store.GetRecovery(row.Name)));
            return new ServiceEditorViewModel(row, startup, recovery, _commands, _app);
        }
        catch (ServiceException ex)
        {
            await _prompts.ShowErrorAsync(ServiceText.Failure(row.DisplayName, ServiceVerb.Configure, ex.Code, row.Info.Status, _app.IsElevated));
            return null;
        }
    }

    /// <summary>Saves the services that are listed, in that order, as a CSV file the user chooses.</summary>
    [RelayCommand]
    private async Task ExportListAsync()
    {
        List<ServiceRow> rows = [.. Services];
        if (await _files.PickSaveFileAsync(Loc.Get("Main.Toolbar.ExportList"), "CSV", "csv", "services") is not { } file) return;

        byte[] csv = Csv.Write(
            ["DisplayName", "Name", "State", "StartupType", "Account", "ProcessId", "CommandLine", "Description"],
            rows.Select(row => new[]
            {
                row.DisplayName, row.Name, row.StateText, ServiceText.Startup(row.Info.Configuration), row.AccountText,
                row.Info.Status.ProcessId > 0 ? row.Info.Status.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture) : "",
                row.Info.Configuration.CommandLine, row.Description
            }));
        try
        {
            await File.WriteAllBytesAsync(file, csv);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await _prompts.ShowErrorAsync(Loc.Format("File.WriteFailedFormat", ex.Message));
        }
    }

    /// <summary>Restarts the app with administrator rights, so that Windows does not ask for every change.</summary>
    [RelayCommand]
    private void RestartElevated() => _app.RestartElevated();

    public void Dispose()
    {
        _disposed = true;
        _catalog.Changed -= OnServicesChanged;
        _settings.Changed -= OnSettingsChanged;
    }

    // Both report on whatever thread they noticed on, and what was posted before the window closed can still arrive after it.
    private void OnServicesChanged(object? sender, ServicesChangedEventArgs change) => _ui.Post(() =>
    {
        if (!_disposed) Show();
    });

    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs change)
    {
        if (Equals(change.Previous.PinnedServices, change.Current.PinnedServices)) return;
        _ui.Post(() =>
        {
            if (_disposed) return;
            foreach (ServiceRow row in _all.Values) row.IsPinned = _pinned.IsPinned(row.Info);
            OnPropertyChanged(nameof(PinText));
            if (View == ServiceView.Pinned) Refilter();
        });
    }

    /// <summary>Brings the rows in line with the newest snapshot of the catalog.</summary>
    private void Show()
    {
        LoadError = _catalog.Problem;
        IReadOnlyDictionary<string, ServiceInfo> now = _catalog.Services;
        if (_reloads == 0) IsLoading = now.Count == 0 && LoadError is null;
        if (ReferenceEquals(now, _shown)) return;
        _shown = now;

        foreach (ServiceInfo info in now.Values)
        {
            if (_all.TryGetValue(info.Name, out ServiceRow? row))
            {
                row.Update(info);
                continue;
            }
            row = new ServiceRow(info) { IsPinned = _pinned.IsPinned(info) };
            row.PinChangeRequested += (changed, pin) => _pinned.SetPinned(changed.Info, pin);
            _all[info.Name] = row;
        }

        List<ServiceRow> gone = [.. _all.Values.Where(row => !now.ContainsKey(row.Name))];
        foreach (ServiceRow row in gone) _all.Remove(row.Name);
        if (_selection.Intersect(gone).Any()) Select([.. _selection.Except(gone)]);
        Refilter();
    }

    /// <summary>Brings <see cref="Services"/> in line with the filters and the sort order, moving as few rows as possible.</summary>
    private void Refilter()
    {
        Services.SyncWith([.. Ordered(_all.Values.Where(Matches))], ListControl);
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(ShowsNothing));
        OnPropertyChanged(nameof(EmptyText));
    }

    private bool IsInView(ServiceRow row) => View switch
    {
        ServiceView.Pinned => row.IsPinned,
        ServiceView.NotRunning => row.ShouldBeRunning,
        ServiceView.NotMicrosoft => !row.Info.Program.IsFromMicrosoft,
        _ => true
    };

    private bool Matches(ServiceRow row)
    {
        bool fits = IsInView(row) && (ServiceStateFilter)StateFilterIndex switch
        {
            ServiceStateFilter.Running => row.State == ServiceState.Running,
            ServiceStateFilter.Stopped => row.State == ServiceState.Stopped,
            ServiceStateFilter.Paused => row.State == ServiceState.Paused,
            _ => true
        };
        fits = fits && (ServiceStartupFilter)StartupFilterIndex switch
        {
            ServiceStartupFilter.Automatic => row.Info.Startup is StartupType.Automatic or StartupType.AutomaticDelayed,
            ServiceStartupFilter.Manual => row.Info.Startup == StartupType.Manual,
            ServiceStartupFilter.Disabled => row.Info.Startup == StartupType.Disabled,
            _ => true
        };
        if (!fits) return false;

        string search = SearchText.Trim();
        return search.Length == 0 || Has(row.DisplayName) || Has(row.Name) || Has(row.Description) || IsInProgram(row.Info)
            // The number of a process, as Task Manager shows it, finds the services in it. A service without a process has the number 0.
            || row.Info.Status.ProcessId is > 0 and var process && process.ToString(System.Globalization.CultureInfo.InvariantCulture) == search;

        // What can be seen of a service is what counts. Folders and arguments do so only for somebody who
        // types a path: "windows" would find nearly every service otherwise, and "network" all that share
        // a host process of that name.
        bool IsInProgram(ServiceInfo info) => search.Contains('\\')
            ? Has(info.Configuration.CommandLine) || Has(info.Program.File)
            : Has(ProgramPath.NameIn(info.Configuration.CommandLine)) || Has(info.Program.File[(info.Program.File.LastIndexOf('\\') + 1)..]);

        bool Has(string text) => text.Contains(search, StringComparison.CurrentCultureIgnoreCase);
    }

    private IEnumerable<ServiceRow> Ordered(IEnumerable<ServiceRow> rows)
    {
        // Services that are equal otherwise go by name, from A to Z whichever way the rest is sorted.
        IOrderedEnumerable<ServiceRow> By<T>(Func<ServiceRow, T> key, IComparer<T>? comparer = null) =>
            (SortAscending ? rows.OrderBy(key, comparer) : rows.OrderByDescending(key, comparer)).ThenBy(row => row.DisplayName, StringComparer.CurrentCultureIgnoreCase);

        return Sort switch
        {
            ServiceSort.State => By(row => Rank(row.State)),
            ServiceSort.Startup => By(row => row.Info.Startup),
            ServiceSort.Account => By(row => row.AccountText, StringComparer.CurrentCultureIgnoreCase),
            _ => By(row => row.DisplayName, StringComparer.CurrentCultureIgnoreCase)
        };
    }

    // What runs comes first, then what is about to change, then the rest.
    private static int Rank(ServiceState state) => state switch
    {
        ServiceState.Running => 0,
        ServiceState.Stopped => 3,
        ServiceState.Paused => 2,
        _ => 1
    };

    private List<ServiceRow> Targets(ServiceRow? row, Func<ServiceRow, bool> fits) => [.. (row is not null ? [row] : _selection).Where(fits)];

    private static ValueList<string> NamesOf(IEnumerable<ServiceRow> rows) => rows.Select(row => row.Name).ToValueList();

    private async Task RunAsync(ServiceVerb verb, List<ServiceRow> rows)
    {
        if (rows.Count == 0) return;
        if (verb is ServiceVerb.Stop or ServiceVerb.Restart && !await AgreesAsync(verb, rows)) return;
        await ExecuteAsync(new ServiceCommand(verb, NamesOf(rows)), rows);
    }

    /// <summary>
    /// Asks before services are stopped, if the settings say so. If others have to be stopped with
    /// them, it asks in any case: nobody can know that from looking at the list.
    /// </summary>
    private async Task<bool> AgreesAsync(ServiceVerb verb, List<ServiceRow> rows)
    {
        IReadOnlyList<string> others = await DependentsOfAsync(rows);
        if (others.Count == 0 && !_settings.Current.ConfirmStop) return true;

        // "Dialog.Stop.OneFormat", "Dialog.Restart.AlsoFormat" and so on.
        string texts = $"Dialog.{verb}.";
        string question = rows.Count == 1 ? Loc.Format(texts + "OneFormat", rows[0].DisplayName) : Loc.Format(texts + "SeveralFormat", rows.Count);
        if (others.Count > 0)
        {
            IEnumerable<string> lines = others.Take(MostNamed).Select(name => "• " + name);
            if (others.Count > MostNamed) lines = lines.Append(Loc.Format("Dialog.AndMoreFormat", others.Count - MostNamed));
            question += "\n\n" + Loc.Get(texts + "Also") + "\n" + string.Join("\n", lines);
        }
        return await _prompts.ConfirmAsync(Loc.Get(texts + "Title"), question, Loc.Get(texts + "Confirm"), isDestructive: others.Count > 0);
    }

    /// <summary>The names of the running services that depend on the given ones and are not among them.</summary>
    private async Task<IReadOnlyList<string>> DependentsOfAsync(List<ServiceRow> rows)
    {
        var dependents = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        await Task.Run(() =>
        {
            foreach (ServiceRow row in rows)
            {
                try
                {
                    foreach (ServiceStatus dependent in _store.GetDependents(row.Name, runningOnly: true)) dependents.TryAdd(dependent.Name, dependent.DisplayName);
                }
                catch (ServiceException)
                {
                    // Whatever is in the way, the command runs into it as well and says so.
                }
            }
        });
        foreach (ServiceRow row in rows) dependents.Remove(row.Name);
        return [.. dependents.Values.Order(StringComparer.CurrentCultureIgnoreCase)];
    }

    private async Task ExecuteAsync(ServiceCommand command, List<ServiceRow> rows)
    {
        foreach (ServiceRow row in rows) row.IsBusy = true;
        CommandOutcome outcome;
        try
        {
            outcome = await _commands.ExecuteAsync(command);
            // The catalog has looked at the services again; the row is not to show the old state for a moment more.
            Show();
        }
        finally
        {
            foreach (ServiceRow row in rows) row.IsBusy = false;
        }
        if (outcome.Failures.Count > 0) await _prompts.ShowErrorAsync(Describe(command.Verb, outcome.Failures));
    }

    private string Describe(ServiceVerb verb, IReadOnlyList<ServiceFailure> failures)
    {
        List<string> lines = [.. failures.Where(failure => failure.Service.Length > 0).Select(failure =>
        {
            ServiceRow? row = Find(failure.Service);
            // A command that gets this far was carried out with administrator rights, or needed none.
            return ServiceText.Failure(row?.DisplayName ?? failure.Service, verb, failure.Code, row?.Info.Status, isElevated: true);
        })];
        if (failures.Count > lines.Count) lines.Add(Loc.Format("Services.Error.OthersFormat", failures.Count - lines.Count));
        return string.Join(Environment.NewLine, lines);
    }
}
