using System.Drawing;
using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;

namespace FluentServices.UITests;

/// <summary>The list of services and what can be done from it, checked against what Windows itself reports afterwards.</summary>
public sealed class ServiceTests : IDisposable
{
    private readonly WindowsServices _windows = new();

    public void Dispose() => _windows.Dispose();

    /// <summary>Every row has the same controls; a screen reader tells them apart by the name of the service.</summary>
    [Fact]
    public void AServiceMadeOutsideTheApp_IsListed_WithControlsThatSayWhichServiceTheyAreFor()
    {
        _windows.Create("Made elsewhere");
        using var app = AppSession.Launch("listed");

        app.SearchService("Made elsewhere");
        app.Snapshot("searched");

        Assert.Equal("Stopped", app.StateInList("Made elsewhere"));
        Assert.Matches("^1 of [0-9]+ services$", app.Require("CountText").Name);
        foreach (string control in new[] { "Select Made elsewhere", "Start Made elsewhere", "Restart Made elsewhere", "Pin Made elsewhere" })
            Assert.True(app.FindByName(control) != null, $"The row has no control called '{control}'.");
    }

    /// <summary>What other programs do to services shows up without pressing Refresh.</summary>
    [Fact]
    public void WhatHappensToAServiceElsewhereWhileTheListIsOpen_ShowsByItself()
    {
        using var app = AppSession.Launch("live");
        Assert.True(app.Find(element => element.ControlType == ControlType.ListItem, 30000) != null, "The list stayed empty.");
        app.Require("SearchBox").TypeText("Arrives later");
        Assert.True(AppSession.Eventually(() => app.Find("EmptyText", 500) is { IsOffscreen: false }), "A service of that name is already there.");

        string name = _windows.Create("Arrives later");
        bool appeared = app.Find(AppSession.IsRowOf("Arrives later"), 15000) != null;
        app.Snapshot("appeared");
        Assert.True(appeared, "The service made with sc.exe did not appear by itself.");

        WindowsServices.Start(name);
        Assert.True(AppSession.Eventually(() => app.StateInList("Arrives later") == "Running", 15), "The list does not say that the service was started.");

        _windows.Delete(name);
        Assert.True(AppSession.Eventually(() => app.Find(AppSession.IsRowOf("Arrives later"), 500) == null, 15), "The removed service stayed in the list.");
    }

    [Fact]
    public void AService_IsStartedAndStoppedFromItsRow_AndStoppingAsksFirst()
    {
        string name = _windows.Create("Starts and stops");
        using var app = AppSession.Launch("start-stop");
        app.SearchService("Starts and stops");

        app.PressInRow("Start Starts and stops");
        Assert.True(AppSession.Eventually(() => WindowsServices.StateOf(name) == "RUNNING"), "The service was not started. " + app.OpenDialogText());
        Assert.True(AppSession.Eventually(() => app.StateInList("Starts and stops") == "Running"), "The list does not say that the service runs.");
        app.Snapshot("running");

        app.PressInRow("Stop Starts and stops");
        app.Require("PrimaryButton");
        app.Snapshot("asked");
        Assert.Contains("Do you want to stop 'Starts and stops'?", app.OpenDialogText());
        Assert.Equal("RUNNING", WindowsServices.StateOf(name));
        app.Require("PrimaryButton").AsButton().Invoke();

        Assert.True(AppSession.Eventually(() => WindowsServices.StateOf(name) == "STOPPED"), "The service was not stopped. " + app.OpenDialogText());
        Assert.True(AppSession.Eventually(() => app.StateInList("Starts and stops") == "Stopped"), "The list does not say that the service was stopped.");
        Assert.Null(app.OpenDialogText());
    }

    /// <summary>
    /// The setting for the question is off, and that is obeyed for a service on its own. Which other
    /// services go down with one, nobody can know from looking at the list, so that is always said.
    /// </summary>
    [Fact]
    public void StoppingAServiceThatOthersNeed_AlwaysAsksAndNamesThem_AndARestartBringsThemBack()
    {
        string needed = _windows.Create("Is needed here");
        string needing = _windows.Create(new ServiceSetup("Needs the other") { DependsOn = [needed] });
        WindowsServices.Start(needing);
        using var app = AppSession.Launch("dependents", AppSession.FirstRunDone(("ConfirmStop", false)));
        app.SearchService("Is needed here");

        app.PressInRow("Restart Is needed here");
        app.Require("PrimaryButton");
        app.Snapshot("asked");
        Assert.Contains("Needs the other", app.OpenDialogText());
        app.Require("PrimaryButton").AsButton().Invoke();
        Assert.True(AppSession.Eventually(() => app.OpenDialogText() is null), "The question stayed open.");
        Assert.True(AppSession.Eventually(() => app.FindByName("Restart Is needed here", ControlType.Button) is { IsEnabled: true }, 40), "The restart did not come to an end.");
        Assert.Equal(("RUNNING", "RUNNING"), (WindowsServices.StateOf(needed), WindowsServices.StateOf(needing)));

        WindowsServices.Stop(needing);
        app.PressInRow("Stop Is needed here");
        Assert.True(AppSession.Eventually(() => WindowsServices.StateOf(needed) == "STOPPED"), "The service was not stopped, or the app asked although it is not to. " + app.OpenDialogText());
    }

    [Fact]
    public void TheStartupType_IsChangedFromTheMenuOfARow()
    {
        string name = _windows.Create("Is switched off");
        using var app = AppSession.Launch("startup-menu");
        app.SearchService("Is switched off");

        OpenStartupMenu(app, "Is switched off");
        app.Snapshot("menu");
        app.Require("RowDelayedItem").Press();
        Assert.True(AppSession.Eventually(() => WindowsServices.SettingsOf(name).Contains("AUTO_START  (DELAYED)")), "The service does not start with Windows. " + app.OpenDialogText());
        // The app then reads the services anew, and takes no other command for this one before that is done.
        Assert.True(AppSession.Eventually(() => app.FindByName("Start Is switched off", ControlType.Button) is { IsEnabled: true }), "The row stayed busy.");

        // This keeps anything from starting the service, so the app asks.
        OpenStartupMenu(app, "Is switched off");
        Assert.True(app.Require("RowDelayedItem").Patterns.Toggle.PatternOrDefault?.ToggleState.Value == ToggleState.On
                    || app.Require("RowDelayedItem").Patterns.SelectionItem.PatternOrDefault?.IsSelected.Value == true, "The menu does not mark the startup type the service has.");
        app.Require("RowDisabledItem").Press();
        app.Require("PrimaryButton").AsButton().Invoke();
        Assert.True(AppSession.Eventually(() => WindowsServices.SettingsOf(name).Contains("DISABLED")), "The service was not disabled. " + app.OpenDialogText());

        Assert.True(AppSession.Eventually(() => app.FindByName("Start Is switched off", ControlType.Button) is { IsEnabled: false }), "The row offers to start a service that is disabled.");
        app.Snapshot("disabled");
    }

    [Fact]
    public void WhatTheEditorSaves_IsWhatWindowsHas_AndWhatTheEditorShowsTheNextTime()
    {
        const string program = @"C:\Windows\System32\cmd.exe /c exit 0";
        string name = _windows.Create("Is edited");
        using var app = AppSession.Launch("editor");
        app.SearchService("Is edited");
        app.OpenEditor("Is edited");
        Assert.Equal("Manual", ChoiceIn(app, "EditorStartup"));
        Assert.Equal("Take no action", ChoiceIn(app, "EditorFirst"));
        Assert.True(app.Find("EditorProgram", 500) is null, "The editor asks for a program although no action runs one.");

        app.Require("EditorStartup").AsComboBox().Select(1);
        app.Require("EditorFirst").AsComboBox().Select(1);
        app.Require("EditorSecond").AsComboBox().Select(1);
        app.Require("EditorLater").AsComboBox().Select(2);
        app.Require("PrimaryButton").AsButton().Invoke();
        Assert.True(AppSession.Eventually(() => ProblemShown(app).Contains("Enter the program")), "The editor does not say that the program is missing.");
        app.Snapshot("program-missing");

        app.Require("EditorProgram").AsTextBox().Text = program;
        NumberIn(app, "EditorRestartDelay").Text = "3";
        app.Require("EditorAlsoAfterErrors").AsCheckBox().Toggle();

        // Enter saves from every field, and with it what was typed into that field right before.
        app.Require("EditorForgetAfter").TypeText("2");
        app.Snapshot("filled");
        Assert.True(ClosesWithEnter(app), "Enter did not save. " + ProblemShown(app));
        Assert.Contains("AUTO_START  (DELAYED)", WindowsServices.SettingsOf(name));
        string recovery = WindowsServices.RecoveryOf(name);
        Assert.Equal(2, recovery.Split("RESTART -- Delay = 180000 milliseconds").Length - 1);
        Assert.Contains("RUN PROCESS", recovery);
        Assert.Contains(program, recovery);
        Assert.Contains("172800", recovery); // seconds
        Assert.Contains("TRUE", recovery);

        app.OpenEditor("Is edited");
        app.Snapshot("reopened");
        Assert.Equal("Automatic (delayed)", ChoiceIn(app, "EditorStartup"));
        Assert.Equal("Restart the service", ChoiceIn(app, "EditorSecond"));
        Assert.Equal("Run a program", ChoiceIn(app, "EditorLater"));
        Assert.Equal(program, app.Require("EditorProgram").AsTextBox().Text);
        Assert.Equal("3", NumberIn(app, "EditorRestartDelay").Text);
        Assert.Equal("2", NumberIn(app, "EditorForgetAfter").Text);
        Assert.True(app.Require("EditorAlsoAfterErrors").AsCheckBox().IsChecked);
        app.Require("CloseButton").Press();
    }

    [Fact]
    public void TheDetails_ShowHowAServiceIsSetUp_AndWhatWindowsWroteDownAboutIt()
    {
        string needed = _windows.Create("Comes first");
        string name = _windows.Create(new ServiceSetup("Has details") { Description = "Shows what there is to know.", Start = "auto", DependsOn = [needed] });
        WindowsServices.Start(name, Does.Crash);
        WindowsServices.WaitFor(name, "STOPPED");
        using var app = AppSession.Launch("details");
        app.SearchService("Has details");

        app.OpenDetails("Has details");

        app.Snapshot("details");
        Assert.Equal(name, app.Require("DetailsName").Name);
        Assert.Equal("Stopped", app.Require("DetailsState").Name);
        Assert.Equal("Automatic", app.Require("DetailsStartup").Name);
        Assert.Equal("Local System", app.Require("DetailsAccount").Name);
        Assert.Equal(WindowsServices.ProgramFile, app.Require("DetailsProgram").Name, ignoreCase: true);
        Assert.True(app.FindByName("Comes first (Running)", ControlType.Text) != null, "The details do not name the service that this one depends on, with what it is doing.");
        Assert.True(app.Find("DetailsStopButton", 500) is null, "The details offer to stop a service that does not run.");

        // The log is a moment behind what happens.
        bool recorded = AppSession.Eventually(() =>
        {
            if (AppSession.TextIn(app.Require("DetailsHistory")).Contains("Stopped unexpectedly")) return true;
            app.Require("DetailsReloadButton").Press();
            Thread.Sleep(1000);
            return false;
        }, 40);
        app.Snapshot("history");
        Assert.True(recorded, "The history does not show that the service crashed. " + AppSession.TextIn(app.Require("DetailsHistory")));

        app.Require("DetailsStartButton").Press();
        Assert.True(AppSession.Eventually(() => WindowsServices.StateOf(name) == "RUNNING"), "The button in the details did not start the service. " + app.OpenDialogText());
    }

    [Fact]
    public void AServiceThatDoesNotStart_IsReportedWithTheReason()
    {
        _windows.Create(new ServiceSetup("Refuses to start") { Told = [Does.FailToStart(error: 2)] });
        using var app = AppSession.Launch("start-fails");
        app.SearchService("Refuses to start");

        app.PressInRow("Start Refuses to start");

        Assert.True(app.Find("CloseButton", 30000) != null, "The app does not say that the service did not start.");
        app.Snapshot("message");
        string message = app.OpenDialogText() ?? "";
        Assert.Contains("'Refuses to start'", message);
        Assert.Contains("cannot find the file", message);
        app.Require("CloseButton").Press();
        Assert.True(AppSession.Eventually(() => app.OpenDialogText() is null), "The message did not close.");
        Assert.False(app.HasExited);
    }

    [Fact]
    public void APinnedService_IsAmongThePinnedOnes_AlsoAtTheNextStart()
    {
        string name = _windows.Create("Is pinned");
        string settingsAfterwards;
        using (var app = AppSession.Launch("pin"))
        {
            app.SearchService("Is pinned");
            Pin(app, "Is pinned").Toggle();
            Assert.True(AppSession.Eventually(() => app.SavedSetting("PinnedServices")?.Contains(name) == true), "settings.json does not hold the pinned service.");
            app.Require("NavPinned").Press();
            Assert.True(AppSession.Eventually(() => app.SavedSetting("LastView") == "Pinned"), "settings.json does not say which services were shown last.");
            settingsAfterwards = File.ReadAllText(Path.Combine(app.DataDir, "settings.json"));
        }

        using var next = AppSession.Launch("pin-next-start", settingsAfterwards);

        Assert.True(next.Find(AppSession.IsRowOf("Is pinned"), 20000) != null, "The pinned service is not shown.");
        next.Snapshot("pinned");
        Assert.Equal("Pinned", next.Require("PageTitle").Name);
        Assert.Equal(1, RowsIn(next));
        Assert.True(next.Require("NavPinned").Patterns.SelectionItem.Pattern.IsSelected.Value, "The pane does not say that the list shows the pinned services.");

        Pin(next, "Is pinned").Toggle();
        Assert.True(AppSession.Eventually(() => next.Find("EmptyText", 500) is { IsOffscreen: false }), "The service is still shown among the pinned ones without its pin.");
        next.Snapshot("nothing-pinned");
    }

    [Fact]
    public void SeveralServices_AreStartedAndStoppedAtOnce()
    {
        string first = _windows.Create("Together one"), second = _windows.Create("Together two");
        using var app = AppSession.Launch("several");
        app.Require("SearchBox").TypeText("Together");
        Assert.True(AppSession.Eventually(() => RowsIn(app) == 2), "The list does not show the two services.");

        foreach (string service in new[] { "Together one", "Together two" }) Tick(app, service);
        Assert.Equal("2 selected", app.Require("SelectionCount").Name);
        app.Snapshot("selected");

        app.Require("BatchStartButton").Press();
        Assert.True(AppSession.Eventually(() => WindowsServices.StateOf(first) == "RUNNING" && WindowsServices.StateOf(second) == "RUNNING"), "The services were not both started. " + app.OpenDialogText());
        Assert.True(AppSession.Eventually(() => app.StateInList("Together one") == "Running" && app.StateInList("Together two") == "Running"), "The list does not say that both services run.");

        app.Require("BatchStopButton").Press();
        app.Require("PrimaryButton");
        Assert.Contains("Do you want to stop 2 services?", app.OpenDialogText());
        app.Require("PrimaryButton").AsButton().Invoke();
        Assert.True(AppSession.Eventually(() => WindowsServices.StateOf(first) == "STOPPED" && WindowsServices.StateOf(second) == "STOPPED"), "The services were not both stopped. " + app.OpenDialogText());
    }

    /// <summary>
    /// Sorted by status, a service that starts goes up past others. The rows it passes stay selected,
    /// and a row that changes place itself takes the selection and the keyboard along.
    /// </summary>
    [Fact]
    public void SortedByStatus_WhatIsSelected_StaysSelected_WhenServicesChangePlace()
    {
        foreach (string service in new[] { "Changes place A", "Changes place B", "Changes place D" }) _windows.Create(service);
        string startsElsewhere = _windows.Create("Changes place C");
        using var app = AppSession.Launch("sorted");
        app.Require("SearchBox").TypeText("Changes place");
        Assert.True(AppSession.Eventually(() => RowsIn(app) == 4), "The list does not show the four services.");
        app.ToolbarButton("SortButton").Press();
        app.Require("SortByStateItem").Press();
        foreach (string service in new[] { "Changes place A", "Changes place B" }) Tick(app, service);
        Assert.Equal("2 selected", app.Require("SelectionCount").Name);

        WindowsServices.Start(startsElsewhere);
        AssertTheOrder("Changes place C, Running", "Changes place A, Stopped", "Changes place B, Stopped", "Changes place D, Stopped");
        app.Snapshot("another-started");
        Assert.Equal(["Changes place A, Stopped", "Changes place B, Stopped"], SelectedRows());

        FocusRow(app, "Changes place B");
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.ENTER);
        AssertTheOrder("Changes place B, Running", "Changes place C, Running", "Changes place A, Stopped", "Changes place D, Stopped");
        app.Snapshot("selected-one-started");
        Assert.Equal(["Changes place B, Running"], SelectedRows());
        Assert.True(AppSession.Eventually(() => app.Find(AppSession.IsRowOf("Changes place B"))!.Properties.HasKeyboardFocus.Value, 5), "The row lost the keyboard when it changed place.");

        void AssertTheOrder(params string[] expected)
        {
            string[] rows = [];
            bool inOrder = AppSession.Eventually(() => (rows = [.. Rows().Select(row => row.Name)]).SequenceEqual(expected), 30);
            Assert.True(inOrder, $"The list shows {string.Join("; ", rows)} instead of {string.Join("; ", expected)}. {app.OpenDialogText()}");
        }

        IEnumerable<AutomationElement> Rows() =>
            AppSession.Walk(app.Require("ServiceList")).Where(element => element.Is(ControlType.ListItem)).OrderBy(row => row.BoundingRectangle.Top);

        string[] SelectedRows() => [.. Rows().Where(row => row.Patterns.SelectionItem.Pattern.IsSelected.Value).Select(row => row.Name)];
    }

    [Fact]
    public void TheKeysOfTheList_DoWhatTheOverviewSays()
    {
        string name = _windows.Create("Obeys the keyboard");
        using var app = AppSession.Launch("keys", AppSession.FirstRunDone(("ConfirmStop", false)));
        app.SearchService("Obeys the keyboard");

        FocusRow(app, "Obeys the keyboard");
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.ENTER);
        Assert.True(AppSession.Eventually(() => app.StateInList("Obeys the keyboard") == "Running"), "Ctrl+Enter did not start the service. " + app.OpenDialogText());

        FocusRow(app, "Obeys the keyboard");
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_D);
        Assert.True(AppSession.Eventually(() => app.SavedSetting("PinnedServices")?.Contains(name) == true), "Ctrl+D did not pin the service.");

        // The menu of the row opens for the keyboard as well. This service is pinned by now, which tells that it is the menu of this row.
        FocusRow(app, "Obeys the keyboard");
        Keyboard.TypeSimultaneously(VirtualKeyShort.SHIFT, VirtualKeyShort.F10);
        AutomationElement? pin = app.Find("RowPinItem", 10000);
        app.Snapshot("menu");
        Assert.True(pin != null, "Shift+F10 did not open the menu of the row.");
        Assert.Equal("Unpin", pin.Name);
        pin.Press();
        Assert.True(AppSession.Eventually(() => app.SavedSetting("PinnedServices")?.Contains(name) == false), "Unpin in the menu did not take the pin off the service.");

        FocusRow(app, "Obeys the keyboard");
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_E);
        Assert.True(app.Find("EditorStartup", 10000) != null, "Ctrl+E did not open the editor.");
        app.Require("CloseButton").Press();
        Assert.True(AppSession.Eventually(() => app.Find("EditorStartup", 500) is null), "The editor did not close.");

        FocusRow(app, "Obeys the keyboard");
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.SHIFT, VirtualKeyShort.ENTER);
        Assert.True(AppSession.Eventually(() => WindowsServices.StateOf(name) == "STOPPED"), "Ctrl+Shift+Enter did not stop the service. " + app.OpenDialogText());

        app.Window.WaitForTheForeground();
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_F);
        Assert.True(AppSession.Eventually(() => app.Automation.FocusedElement() is { } focused && (focused.Parent?.AutomationId == "SearchBox" || focused.AutomationId == "SearchBox")), "Ctrl+F did not go to the search box.");
    }

    [Fact]
    public void TheShortcutOverview_ListsTheKeysOfTheList()
    {
        using var app = AppSession.Launch("shortcuts");

        app.ToolbarButton("ShortcutsButton").Press();

        Assert.True(app.Find(element => element.Name == "Ctrl+Enter", 10000) != null, "The overview did not open or does not list Ctrl+Enter.");
        Assert.NotNull(app.FindByName("Start the selected services"));
        app.Snapshot("shortcuts");
    }

    [Fact]
    public void TheFilters_NarrowTheList()
    {
        _windows.Create(new ServiceSetup("Is filtered") { Start = "disabled" });
        using var app = AppSession.Launch("filters");
        app.SearchService("Is filtered");

        app.Require("StateFilterBox").AsComboBox().Select(1); // all, running, stopped, paused
        Assert.True(AppSession.Eventually(() => RowsIn(app) == 0), "A service that is stopped is shown among those that run.");
        app.Require("StateFilterBox").AsComboBox().Select(2);
        app.Require("StartupFilterBox").AsComboBox().Select(3); // all, automatic, manual, disabled
        Assert.True(AppSession.Eventually(() => RowsIn(app) == 1), "The service is not shown among those that are stopped and disabled.");
        app.Snapshot("filtered");
    }

    /// <summary>
    /// The list reuses its rows as it scrolls. The pin of a row must never take that for the user
    /// pinning a service.
    /// </summary>
    [Fact]
    public void ScrollingThroughTheList_PinsNothing_AndLetsGoOfNoPin()
    {
        string name = _windows.Create("Stays pinned");
        using var app = AppSession.Launch("scroll", AppSession.FirstRunDone(("PinnedServices", new JsonArray(name))));
        Assert.True(app.Find(element => element.ControlType == ControlType.ListItem, 30000) != null, "The list stayed empty.");

        var scroll = app.Require("ServiceList").Patterns.Scroll.Pattern;
        Assert.True(AppSession.Eventually(() => scroll.VerticallyScrollable.Value), "The list does not scroll, so no row is ever reused.");
        for (int page = 0; page < 300 && scroll.VerticalScrollPercent.Value < 100; page++)
        {
            scroll.Scroll(ScrollAmount.NoAmount, ScrollAmount.LargeIncrement);
            Thread.Sleep(40);
        }
        app.Snapshot("bottom");
        for (int page = 0; page < 300 && scroll.VerticalScrollPercent.Value > 0; page++)
        {
            scroll.Scroll(ScrollAmount.NoAmount, ScrollAmount.LargeDecrement);
            Thread.Sleep(40);
        }
        Thread.Sleep(1000); // settings are written half a second after a change

        Assert.Null(app.OpenDialogText());
        Assert.Equal([name], JsonNode.Parse(app.SavedSetting("PinnedServices")!)!.AsArray().Select(pinned => (string)pinned!));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InANarrowWindow_ADialogGivesWay_InsteadOfBeingCutOff(bool editor)
    {
        // Everything there is a button for. German has the longest texts.
        string name = _windows.Create(new ServiceSetup("Is seen narrow") { Told = [Does.Pause] });
        WindowsServices.Start(name);
        using var app = AppSession.Launch(editor ? "editor-narrow" : "details-narrow", AppSession.FirstRunDone(("Language", "de-DE")));
        app.SearchService("Is seen narrow");
        if (editor) app.OpenEditor("Is seen narrow");
        else app.OpenDetails("Is seen narrow");

        app.Resize(560, 800);
        app.Snapshot("narrow");

        // What is furthest to the right.
        Rectangle window = app.Window.BoundingRectangle;
        foreach (string id in editor ? new[] { "EditorStartup", "EditorFirst" } : ["DetailsEditButton", "DetailsPeriod", "DetailsCopyButton"])
        {
            var control = app.Require(id);
            Rectangle bounds = control.BoundingRectangle;
            Assert.False(control.IsOffscreen, $"{id} cannot be seen.");
            Assert.True(bounds.Left >= window.Left && bounds.Right <= window.Right, $"{id} at {bounds} is not inside the window at {window}.");
        }
    }

    private static void OpenStartupMenu(AppSession app, string displayName)
    {
        app.OpenRowMenu(displayName, "RowStartupMenu").Patterns.ExpandCollapse.Pattern.Expand();
        app.Require("RowDisabledItem");
    }

    /// <summary>Selects the row of a service and gives it the keyboard.</summary>
    private static void FocusRow(AppSession app, string displayName)
    {
        AutomationElement row = app.Find(AppSession.IsRowOf(displayName), 10000) ?? throw new InvalidOperationException($"The service '{displayName}' is not in the list.");
        app.Window.WaitForTheForeground();
        row.Patterns.SelectionItem.Pattern.Select();
        row.Focus();
        Thread.Sleep(300);
    }

    /// <summary>Selects a row, or lets go of it, with its check box.</summary>
    private static void Tick(AppSession app, string displayName) =>
        (app.FindByName("Select " + displayName, ControlType.CheckBox) ?? throw new InvalidOperationException($"The row of '{displayName}' has no check box.")).AsCheckBox().Toggle();

    /// <summary>Presses Enter in the editor, once more if the key got lost on the way, and says whether that closed it.</summary>
    private static bool ClosesWithEnter(AppSession app) => AppSession.Eventually(() =>
    {
        if (app.Find("EditorStartup", 0) is null) return true;
        app.Window.WaitForTheForeground();
        Keyboard.Type(VirtualKeyShort.ENTER);
        return AppSession.Eventually(() => app.Find("EditorStartup", 0) is null, 10);
    }, seconds: 40);

    private static ToggleButton Pin(AppSession app, string displayName) =>
        (app.FindByName("Pin " + displayName, ControlType.Button, 10000) ?? throw new InvalidOperationException($"The row of '{displayName}' has no pin.")).AsToggleButton();

    private static int RowsIn(AppSession app) => AppSession.Walk(app.Require("ServiceList")).Count(element => element.Is(ControlType.ListItem));

    private static string? ChoiceIn(AppSession app, string automationId) => app.Require(automationId).AsComboBox().SelectedItem?.Name;

    /// <summary>The text box of a box for numbers.</summary>
    private static TextBox NumberIn(AppSession app, string automationId) =>
        (AppSession.Walk(app.Require(automationId)).FirstOrDefault(element => element.Is(ControlType.Edit))
         ?? throw new InvalidOperationException($"{automationId} has no text box.")).AsTextBox();

    private static string ProblemShown(AppSession app) =>
        app.Find("EditorProblem", 500) is { } bar ? $"The editor says: {AppSession.TextIn(bar)}" : "";
}
