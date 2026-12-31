using FluentServices.Services;
using FluentServices.Settings;
using FluentServices.Tests.Support;
using FluentServices.ViewModels;

namespace FluentServices.Tests.ViewModels;

public sealed class ServicesViewModelTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private readonly FakeServiceStore _store = new();
    private readonly FakeElevation _elevation = new();
    private readonly FakeAppLifetime _app = new();
    private readonly ScriptedPrompts _prompts = new();
    private readonly ScriptedFilePicker _files = new();
    private readonly FakeClipboard _clipboard = new();
    private readonly SettingsStore _settings;
    private readonly ServiceCatalog _catalog;
    private readonly ServiceCommands _commands;
    private readonly PinnedServices _pinned;

    public ServicesViewModelTests()
    {
        _settings = new SettingsStore(_folder.Paths);
        _catalog = new ServiceCatalog(_store, new FakeServicePrograms(), TimeProvider.System);
        _commands = new ServiceCommands(new ServiceCommandRunner(_store, wait: _ => { }), _elevation, _app, _catalog);
        _pinned = new PinnedServices(_settings, _catalog, _commands, new RecordingNotifier());
    }

    public void Dispose()
    {
        _pinned.Dispose();
        _catalog.Dispose();
        _settings.Dispose();
        _folder.Dispose();
    }

    private ServicesViewModel NewList() => new(_catalog, _store, _commands, _pinned, _settings, _prompts, _files, _clipboard, _app, new InlineUiThread());

    private async Task<ServicesViewModel> LoadedListAsync()
    {
        await _catalog.ReloadAsync();
        return NewList();
    }

    private static string[] Names(ServicesViewModel list) => [.. list.Services.Select(row => row.Name)];

    private static void Select(ServicesViewModel list, params string[] names) => list.Select([.. names.Select(name => list.Find(name)!)]);

    [Fact]
    public async Task UntilTheServicesAreRead_TheListLoads_AndThenFillsItself()
    {
        _store.Add("B").Add("A");
        ServicesViewModel list = NewList();
        Assert.True(list.IsLoading);
        Assert.False(list.ShowsNothing);

        await _catalog.LookAsync();

        Assert.False(list.IsLoading);
        Assert.Equal(["A", "B"], Names(list));
        Assert.Equal("Services.CountFormat", list.CountText);
    }

    [Fact]
    public async Task WhatAnyProgramDoesToAService_ShowsOnItsRow_WhichStaysTheSame()
    {
        _store.Add("Spooler");
        ServicesViewModel list = await LoadedListAsync();
        ServiceRow row = list.Services[0];
        var changed = new List<string?>();
        row.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        _store.Set("Spooler", ServiceState.Stopped);
        await _catalog.LookAsync();

        Assert.Same(row, list.Services[0]);
        Assert.Equal(ServiceState.Stopped, row.State);
        Assert.Contains("", changed);
        Assert.True(row.CanStart);
        Assert.False(row.CanStop);
    }

    [Fact]
    public async Task AServiceThatIsGone_LeavesTheListAndTheSelection()
    {
        _store.Add("A").Add("B");
        ServicesViewModel list = await LoadedListAsync();
        Select(list, "A", "B");

        _store.Remove("A");
        await _catalog.LookAsync();

        Assert.Equal(["B"], Names(list));
        Assert.Equal("B", list.SelectedService?.Name);
    }

    [Theory]
    [InlineData("print", "Spooler")]
    [InlineData("SPOOLER", "Spooler")]
    [InlineData("documents", "Spooler")]
    [InlineData("audiodg", "Audiosrv")]
    [InlineData("  sound ", "Audiosrv")]
    [InlineData("nothing like it", null)]
    public async Task TheSearch_LooksAtBothNamesTheDescriptionAndTheProgram(string search, string? expected)
    {
        _store.Add("Spooler", displayName: "Print Queue", description: "Keeps documents.").Add("Audiosrv", displayName: "Sound", commandLine: @"C:\Windows\audiodg.exe");
        ServicesViewModel list = await LoadedListAsync();

        list.SearchText = search;

        Assert.Equal(expected is null ? [] : [expected], Names(list));
        Assert.Equal(expected is null, list.ShowsNothing);
        Assert.Equal("Services.CountOfFormat", list.CountText);
    }

    /// <summary>Nearly every service of Windows is somewhere in C:\Windows. Who types "windows" does not mean that.</summary>
    [Theory]
    [InlineData("windows", new[] { "Update" })]
    [InlineData("system32", new string[0])]
    [InlineData("netsvcs", new string[0])]
    [InlineData("svchost", new[] { "Task", "Update" })]
    [InlineData(@"c:\windows", new[] { "Task", "Update" })]
    [InlineData(@"D:\Tools", new[] { "Mine" })]
    public async Task WhereAProgramIsAndItsArguments_CountOnlyForSomebodyWhoTypesAPath(string search, string[] expected)
    {
        const string host = @"C:\Windows\System32\svchost.exe -k netsvcs -p";
        _store.Add("Update", displayName: "Windows Update", commandLine: host).Add("Task", displayName: "Task Scheduler", commandLine: host)
            .Add("Mine", displayName: "My tool", commandLine: "\"D:\\Tools\\tool.exe\"");
        ServicesViewModel list = await LoadedListAsync();

        list.SearchText = search;

        Assert.Equal(expected, Names(list).Order());
    }

    [Fact]
    public async Task TheNumberOfAProcess_FindsTheServicesInIt()
    {
        _store.Add("A").Add("B").Add("Stopped", ServiceState.Stopped);
        ServicesViewModel list = await LoadedListAsync();

        list.SearchText = list.Find("B")!.Info.Status.ProcessId.ToString();
        Assert.Equal(["B"], Names(list));

        // What does not run has no process, and so none that anybody could look for.
        list.SearchText = "0";
        Assert.Empty(list.Services);
    }

    [Theory]
    [InlineData(ServiceStateFilter.All, new[] { "Down", "Halted", "Off", "Up" })]
    [InlineData(ServiceStateFilter.Running, new[] { "Up" })]
    [InlineData(ServiceStateFilter.Stopped, new[] { "Down", "Off" })]
    [InlineData(ServiceStateFilter.Paused, new[] { "Halted" })]
    public async Task TheStateFilter_ShowsServicesInThatState(ServiceStateFilter filter, string[] expected)
    {
        _store.Add("Up").Add("Down", ServiceState.Stopped).Add("Halted", ServiceState.Paused).Add("Off", ServiceState.Stopped, StartupType.Disabled);
        ServicesViewModel list = await LoadedListAsync();

        list.StateFilterIndex = (int)filter;

        Assert.Equal(expected, Names(list));
    }

    [Theory]
    [InlineData(ServiceStartupFilter.Automatic, new[] { "Auto", "Delayed" })]
    [InlineData(ServiceStartupFilter.Manual, new[] { "Manual" })]
    [InlineData(ServiceStartupFilter.Disabled, new[] { "Off" })]
    public async Task TheStartupFilter_CountsADelayedStartAsAutomatic(ServiceStartupFilter filter, string[] expected)
    {
        _store.Add("Auto").Add("Delayed", startup: StartupType.AutomaticDelayed).Add("Manual", startup: StartupType.Manual).Add("Off", ServiceState.Stopped, StartupType.Disabled);
        ServicesViewModel list = await LoadedListAsync();

        list.StartupFilterIndex = (int)filter;

        Assert.Equal(expected, Names(list));
    }

    [Theory]
    [InlineData(ServiceView.Pinned, new[] { "Mine" })]
    [InlineData(ServiceView.NotRunning, new[] { "Fallen" })]
    [InlineData(ServiceView.NotMicrosoft, new[] { "Fallen", "Mine" })]
    public async Task AView_IsAboutSomeOfTheServices_AndIsRememberedForTheNextStart(ServiceView view, string[] expected)
    {
        _store.Add("Mine").Add("Fallen", ServiceState.Stopped).Add("Triggered", ServiceState.Stopped, hasTriggers: true, commandLine: @"C:\Windows\a.exe").Add("Windows", commandLine: @"C:\Windows\b.exe");
        _settings.Update(settings => settings with { PinnedServices = ["Mine"] });
        ServicesViewModel list = await LoadedListAsync();

        list.View = view;

        Assert.Equal(expected, Names(list));
        Assert.Equal(expected, Names(NewList()));
    }

    /// <summary>"All good" and "nothing is pinned yet" must not be said when the search or a filter hides what there is.</summary>
    [Fact]
    public async Task AnEmptyList_SaysThatAViewHasNothing_OnlyWhenThatIsSo()
    {
        _store.Add("Up").Add("Down", ServiceState.Stopped);
        ServicesViewModel list = await LoadedListAsync();
        string shown = "";
        list.PropertyChanged += (_, e) => shown = e.PropertyName == nameof(list.EmptyText) ? list.EmptyText : shown;

        list.View = ServiceView.Pinned;
        Assert.Equal("Services.Empty.Pinned", shown);
        list.SearchText = "nothing like it";
        Assert.Equal("Services.Empty.Pinned", shown);
        _pinned.SetPinned([_catalog.Services["Up"]], true);
        Assert.Equal("Services.Empty.Filtered", shown);

        list.View = ServiceView.NotRunning;
        Assert.Equal("Services.Empty.Filtered", shown);
        list.SearchText = "";
        list.StateFilterIndex = (int)ServiceStateFilter.Running;
        Assert.Equal("Services.Empty.Filtered", shown);
        _store.Set("Down", ServiceState.Running);
        await _catalog.LookAsync();
        list.StateFilterIndex = (int)ServiceStateFilter.All;
        Assert.Equal("Services.Empty.NotRunning", shown);

        // Nobody knows by now whether all is well.
        _store.ListingFails = 5;
        await _catalog.LookAsync();
        Assert.Equal("Services.Empty.Filtered", shown);
        Assert.True(list.ShowsNothing);
    }

    [Fact]
    public async Task Sorting_ByTheSameAgain_TurnsItAround_AndEqualServicesStayInAlphabeticalOrder()
    {
        _store.Add("C", ServiceState.Stopped).Add("A").Add("D").Add("B", ServiceState.Stopped);
        ServicesViewModel list = await LoadedListAsync();
        Assert.Equal(["A", "B", "C", "D"], Names(list));

        list.SortByCommand.Execute(ServiceSort.State);
        Assert.Equal(["A", "D", "B", "C"], Names(list));

        list.SortByCommand.Execute(ServiceSort.State);
        Assert.Equal(["B", "C", "A", "D"], Names(list));

        list.SortByCommand.Execute(ServiceSort.Name);
        Assert.Equal(["A", "B", "C", "D"], Names(list));
    }

    /// <summary>Sorted by status, a service that starts or stops goes past others, and what is selected must not change by that.</summary>
    [Fact]
    public async Task ServicesThatChangePlace_LeaveTheSelectionAsItIs()
    {
        foreach (string name in new[] { "A", "B", "C", "D", "E" }) _store.Add(name, ServiceState.Stopped, StartupType.Manual);
        _store.Add("F").Add("G");
        ServicesViewModel list = await LoadedListAsync();
        list.SortByCommand.Execute(ServiceSort.State);
        var control = new FakeListControl(list.Services);
        control.SelectionChanged += rows => list.Select([.. rows.Cast<ServiceRow>()]);
        list.ListControl = control;
        foreach (string name in new[] { "C", "D" }) control.SelectedItems.Add(list.Find(name)!);
        control.FocusedItem = list.Find("D");

        // Another program starts one that is not selected.
        _store.Set("E", ServiceState.Running);
        await _catalog.LookAsync();
        Assert.Equal(["E", "F", "G", "A", "B", "C", "D"], Names(list));
        Assert.Equal(["C", "D"], SelectedNames());

        await list.StartCommand.ExecuteAsync(null);
        Assert.Equal(["C", "D", "E", "F", "G", "A", "B"], Names(list));
        Assert.Equal(["C", "D"], SelectedNames());
        Assert.Same(list.Find("D"), control.FocusedItem);
        Assert.Equal(["C", "D"], list.Services.Where(row => row.IsSelected).Select(row => row.Name));

        list.SortByCommand.Execute(ServiceSort.State);
        Assert.Equal(["A", "B", "C", "D", "E", "F", "G"], Names(list));
        Assert.Equal(["C", "D"], SelectedNames());

        string[] SelectedNames() => [.. control.SelectedItems.Cast<ServiceRow>().Select(row => row.Name).Order()];
    }

    [Fact]
    public async Task ACommand_IsForTheGivenService_OrElseForTheSelectedOnesItMakesSenseFor()
    {
        _store.Add("Up").Add("Down", ServiceState.Stopped).Add("Off", ServiceState.Stopped, StartupType.Disabled).Add("Other", ServiceState.Stopped);
        ServicesViewModel list = await LoadedListAsync();
        Select(list, "Up", "Down", "Off");

        await list.StartCommand.ExecuteAsync(null);
        await list.StartCommand.ExecuteAsync(list.Find("Other"));

        Assert.Equal(["Start Down", "Start Other"], _store.Calls);
        Assert.Equal(ServiceState.Running, list.Find("Down")!.State);
        Assert.Empty(_prompts.Shown);
    }

    [Fact]
    public async Task Stopping_IsAskedFirst_UnlessTheSettingsSayOtherwise()
    {
        _store.Add("A").Add("B");
        ServicesViewModel list = await LoadedListAsync();
        _prompts.Confirm = false;

        await list.StopCommand.ExecuteAsync(list.Find("A"));
        Assert.Equal(["Dialog.Stop.Title: Dialog.Stop.OneFormat [Dialog.Stop.Confirm]"], _prompts.Shown);
        Assert.Empty(_store.Calls);

        _settings.Update(settings => settings with { ConfirmStop = false });
        await list.StopCommand.ExecuteAsync(list.Find("A"));
        Assert.Single(_prompts.Shown);
        Assert.Equal(["Stop A"], _store.Calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhenOthersHaveToStopToo_TheyAreNamed_WhateverTheSettingsSay(bool restart)
    {
        _store.Add("Base").Add("Top", displayName: "The one on top", dependsOn: ["Base"]).Add("Idle", ServiceState.Stopped, displayName: "Idle one", dependsOn: ["Base"]);
        _settings.Update(settings => settings with { ConfirmStop = false });
        ServicesViewModel list = await LoadedListAsync();

        await (restart ? list.RestartCommand : list.StopCommand).ExecuteAsync(list.Find("Base"));

        string question = Assert.Single(_prompts.Shown);
        Assert.StartsWith(restart ? "Dialog.Restart." : "Dialog.Stop.", question);
        Assert.Contains("• The one on top", question);
        Assert.DoesNotContain("Idle one", question);
        Assert.Equal(restart ? 4 : 2, _store.Calls.Count);
    }

    [Fact]
    public async Task ThoseThatAreStoppedAnyway_AreNotNamedAsAConsequence()
    {
        _store.Add("Base").Add("Top", dependsOn: ["Base"]);
        ServicesViewModel list = await LoadedListAsync();
        Select(list, "Base", "Top");

        await list.StopCommand.ExecuteAsync(null);

        Assert.Equal(["Dialog.Stop.Title: Dialog.Stop.SeveralFormat [Dialog.Stop.Confirm]"], _prompts.Shown);
    }

    [Fact]
    public async Task ALongListOfConsequences_IsCutShort()
    {
        _store.Add("Base");
        for (int i = 0; i < 12; i++) _store.Add($"Top{i:00}", dependsOn: ["Base"]);
        ServicesViewModel list = await LoadedListAsync();

        await list.StopCommand.ExecuteAsync(list.Find("Base"));

        string question = Assert.Single(_prompts.Shown);
        Assert.Equal(8, question.Split('•').Length - 1);
        Assert.Contains("Dialog.AndMoreFormat", question);
    }

    [Fact]
    public async Task WhileACommandIsUnderWay_TheRowIsBusy_AndTheOthersAreNot()
    {
        _store.Add("Slow", ServiceState.Stopped).Add("Other", ServiceState.Stopped);
        ServicesViewModel list = await LoadedListAsync();
        using var hold = new ManualResetEventSlim();
        _store.OnStart("Slow", status =>
        {
            hold.Wait(TimeSpan.FromSeconds(30));
            return status with { State = ServiceState.Running };
        });
        ServiceRow slow = list.Find("Slow")!;

        Task starting = list.StartCommand.ExecuteAsync(slow);

        Assert.True(slow.IsBusy);
        Assert.False(slow.CanStart);
        Assert.True(list.Find("Other")!.CanStart);
        Assert.True(list.StartCommand.CanExecute(list.Find("Other")));

        hold.Set();
        await starting;
        Assert.False(slow.IsBusy);
        Assert.Equal(ServiceState.Running, slow.State);
    }

    [Fact]
    public async Task WhatFailed_IsReportedInOneMessage()
    {
        _store.Add("A", ServiceState.Stopped).Add("B", ServiceState.Stopped).Protect("A").Protect("B");
        _elevation.Failures = [new ServiceFailure("A", ServiceErrors.LogonFailed), new ServiceFailure("", 0)];
        ServicesViewModel list = await LoadedListAsync();
        Select(list, "A", "B");

        await list.StartCommand.ExecuteAsync(null);

        Assert.Equal(["Error: " + string.Join(Environment.NewLine, "Services.Error.LogonFailed", "Services.Error.OthersFormat")], _prompts.Shown);
    }

    [Fact]
    public async Task AUserWhoSaysNoToWindows_IsNotToldThatItDidNotWork()
    {
        _store.Add("A", ServiceState.Stopped).Protect("A");
        _elevation.Consents = false;
        ServicesViewModel list = await LoadedListAsync();

        await list.StartCommand.ExecuteAsync(list.Find("A"));

        Assert.Empty(_prompts.Shown);
        Assert.False(list.Find("A")!.IsBusy);
    }

    [Fact]
    public async Task TheStartupTypeOfSeveralServices_IsChangedInOneGo_AndOnlyWhereItDiffers()
    {
        _store.Add("A").Add("B", startup: StartupType.Manual).Add("C");
        ServicesViewModel list = await LoadedListAsync();
        Select(list, "A", "B", "C");

        await list.SetStartupAsync(null, StartupType.Manual);

        Assert.Equal(["SetStartup A Manual", "SetStartup C Manual"], _store.Calls);
        Assert.All(list.Services, row => Assert.Equal(StartupType.Manual, row.Info.Startup));
        Assert.Empty(_prompts.Shown);
    }

    [Fact]
    public async Task ThePinButton_SaysWhatItDoesToTheSelection()
    {
        _store.Add("A").Add("B");
        ServicesViewModel list = await LoadedListAsync();
        var told = new List<string?>();
        list.PropertyChanged += (_, e) => told.Add(e.PropertyName);

        Select(list, "A", "B");
        Assert.Equal("Service.Pin", list.PinText);
        list.TogglePinCommand.Execute(list.Find("A"));
        Assert.Equal("Service.Pin", list.PinText);

        told.Clear();
        list.TogglePinCommand.Execute(null);
        Assert.Equal("Service.Unpin", list.PinText);
        Assert.Contains(nameof(ServicesViewModel.PinText), told);

        list.TogglePinCommand.Execute(null);
        Assert.Equal("Service.Pin", list.PinText);
    }

    [Fact]
    public async Task DisablingAService_IsAskedFirst()
    {
        _store.Add("A");
        ServicesViewModel list = await LoadedListAsync();
        _prompts.Confirm = false;

        await list.SetStartupAsync(list.Find("A"), StartupType.Disabled);

        Assert.Equal(["Dialog.Disable.Title: Dialog.Disable.OneFormat [Dialog.Disable.Confirm]"], _prompts.Shown);
        Assert.Empty(_store.Calls);
    }

    [Fact]
    public async Task ThePinInARow_SpeaksForItsOwnService_AndFollowsTheSettings()
    {
        _store.Add("A").Add("B");
        ServicesViewModel list = await LoadedListAsync();

        list.Find("A")!.PinSwitch = true;

        Assert.Equal(["A"], _settings.Current.PinnedServices);
        Assert.True(list.Find("A")!.IsPinned);
        Assert.False(list.Find("B")!.IsPinned);

        _settings.Update(settings => settings with { PinnedServices = [] });
        Assert.False(list.Find("A")!.PinSwitch);
    }

    [Fact]
    public async Task PinningASelection_PinsAll_UnlessAllArePinnedAlready()
    {
        _store.Add("A").Add("B").Add("C").Add("Other");
        ServicesViewModel list = await LoadedListAsync();
        list.Find("A")!.PinSwitch = true;
        Select(list, "A", "B", "C");
        // Every change of the settings has all rows look for their pin, so many services must not make many changes.
        int changes = 0;
        _settings.Changed += (_, _) => changes++;

        list.TogglePinCommand.Execute(null);
        Assert.Equal(["A", "B", "C"], _settings.Current.PinnedServices.Order());
        Assert.Equal(1, changes);

        list.TogglePinCommand.Execute(null);
        Assert.Empty(_settings.Current.PinnedServices);
        Assert.Equal(2, changes);
    }

    [Fact]
    public async Task Reveal_LetsGoOfWhatHidesTheService_AndOfNothingElse()
    {
        _store.Add("Mine").Add("Other", ServiceState.Stopped);
        _settings.Update(settings => settings with { PinnedServices = ["Mine"] });
        ServicesViewModel list = await LoadedListAsync();
        list.View = ServiceView.Pinned;

        Assert.Equal("Mine", list.Reveal("mine")?.Name);
        Assert.Equal(ServiceView.Pinned, list.View);

        list.SearchText = "Mine";
        Assert.Equal("Other", list.Reveal("Other")?.Name);
        Assert.Equal(ServiceView.All, list.View);
        Assert.Equal("", list.SearchText);
        Assert.Null(list.Reveal("Gone"));
    }

    [Fact]
    public async Task TheNames_GoToTheClipboard_AndABusyOneIsReported()
    {
        _store.Add("A").Add("B");
        ServicesViewModel list = await LoadedListAsync();
        Select(list, "A", "B");

        await list.CopyNameCommand.ExecuteAsync(null);
        Assert.Equal("A" + Environment.NewLine + "B", _clipboard.Text);

        _clipboard.IsBusy = true;
        await list.CopyNameCommand.ExecuteAsync(list.Find("A"));
        Assert.Equal(["Error: Clipboard.Busy"], _prompts.Shown);
    }

    [Fact]
    public async Task TheExport_HasWhatTheListShows_InItsOrder()
    {
        _store.Add("A", displayName: "Alpha").Add("B", ServiceState.Stopped, displayName: "Beta, the second").Add("C");
        ServicesViewModel list = await LoadedListAsync();
        list.SearchText = "a";
        list.SortByCommand.Execute(ServiceSort.Name);
        list.StateFilterIndex = (int)ServiceStateFilter.All;
        _files.Choice = _folder.File("services.csv");

        await list.ExportListCommand.ExecuteAsync(null);

        string[] lines = File.ReadAllLines(_files.Choice);
        Assert.StartsWith("DisplayName,Name,State,", lines[0].TrimStart('\uFEFF'));
        Assert.StartsWith("\"Beta, the second\",B,", lines[1]);
        Assert.StartsWith("Alpha,A,", lines[2]);
        Assert.Equal(["save csv services"], _files.Asked);
    }

    [Fact]
    public async Task AnExportThatCannotBeWritten_IsReported()
    {
        _store.Add("A");
        ServicesViewModel list = await LoadedListAsync();
        _files.Choice = Path.Combine(_folder.Path, "no such folder", "services.csv");

        await list.ExportListCommand.ExecuteAsync(null);

        Assert.Equal(["Error: File.WriteFailedFormat"], _prompts.Shown);
    }

    [Fact]
    public async Task WhenTheServicesCannotBeRead_TheListSaysSo_AndKeepsWhatItHad()
    {
        _store.Add("A");
        ServicesViewModel list = await LoadedListAsync();

        _store.ListingFails = 1722;
        await list.ReloadAsync();

        Assert.True(list.HasLoadError);
        Assert.Equal(["A"], Names(list));
        Assert.False(list.IsLoading);
    }

    [Fact]
    public async Task WhenTheServicesCouldNeverBeRead_ReloadingInVain_EndsAsWell()
    {
        _store.ListingFails = 1722;
        await _catalog.LookAsync();
        ServicesViewModel list = NewList();

        await list.ReloadAsync();

        Assert.True(list.HasLoadError);
        Assert.False(list.IsLoading);
    }

    [Fact]
    public async Task HowAServiceIsSetUp_ThatWindowsKeepsToItself_CannotBeEdited()
    {
        _store.Add("Secret").Hide("Secret");
        ServicesViewModel list = await LoadedListAsync();

        Assert.Null(await list.EditAsync(list.Find("Secret")!));

        Assert.Equal(["Error: Services.Error.Denied"], _prompts.Shown);
    }

    /// <summary>What another program changed about a service shows in the list only after F5, and the editor cannot wait for that.</summary>
    [Fact]
    public async Task TheEditor_BeginsWithTheStartupTypeTheServiceHasNow_AndWritesOnlyWhatTheUserChanges()
    {
        _store.Add("A");
        ServicesViewModel list = await LoadedListAsync();
        ServiceRow row = list.Find("A")!;
        _store.Configure("A", configuration => configuration with { Startup = StartupType.Disabled });

        ServiceEditorViewModel editor = (await list.EditAsync(row))!;
        Assert.Equal("Startup.Disabled", editor.StartupNames[editor.StartupIndex]);

        // To the list the service is still an automatic one.
        editor.StartupIndex = editor.StartupNames.ToList().IndexOf("Startup.Automatic");
        Assert.True(await editor.SaveAsync());
        Assert.Equal(StartupType.Automatic, _store.ConfigurationOf("A").Startup);

        // Changed once more, while the editor is open, and the list knows of it.
        editor = (await list.EditAsync(row))!;
        _store.Configure("A", configuration => configuration with { Startup = StartupType.Manual });
        await _catalog.ReloadAsync();
        editor.AlsoAfterErrors = true;
        Assert.True(await editor.SaveAsync());
        Assert.Equal(StartupType.Manual, _store.ConfigurationOf("A").Startup);
    }

    [Fact]
    public async Task ADisposedList_StandsStill()
    {
        _store.Add("A");
        ServicesViewModel list = await LoadedListAsync();
        list.Dispose();

        _store.Add("B");
        await _catalog.LookAsync();
        _settings.Update(settings => settings with { PinnedServices = ["A"] });

        Assert.Equal(["A"], Names(list));
        Assert.False(list.Find("A")!.IsPinned);
    }
}
