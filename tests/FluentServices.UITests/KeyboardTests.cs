namespace FluentServices.UITests;

/// <summary>
/// Every page walked through with the Tab key, from its first control until the focus is back
/// there: the controls a page is for have to be on the way, and the focus must not stop at
/// anything a screen reader has no name for.
/// </summary>
[Collection(AccessibilityApp.Collection)]
public sealed class KeyboardTests(AccessibilityApp shared)
{
    [Fact]
    public void OnTheList_TabReachesWhatThePageIsFor_AndStopsAtNothingWithoutAName()
    {
        AppSession app = shared.ShowServices();

        List<FocusStop> stops = app.TabAround("SearchBox");

        Check(app, "the list", stops, "SearchBox", "StateFilterBox", "StartupFilterBox", "RefreshButton|SortButton", "ServiceList");
    }

    [Fact]
    public void OnTheDashboard_TabReachesWhatThePageIsFor_AndStopsAtNothingWithoutAName()
    {
        AppSession app = shared.Show("NavDashboard", "Dashboard");
        app.Require("TotalFigure", 30000);

        List<FocusStop> stops = app.TabAround("DashboardRefreshButton");

        Check(app, "the dashboard", stops, "DashboardRefreshButton", "PinnedList", "NotRunningList", "LogFilterAll|LogFilterProblems|LogFilterChanges", "DashboardLog");
    }

    [Fact]
    public void InTheSettings_TabReachesWhatThePageIsFor_AndStopsAtNothingWithoutAName()
    {
        AppSession app = shared.Show("NavSettings", "Settings");
        app.Require("ThemeChoice", 30000);

        List<FocusStop> stops = app.TabAround("ThemeChoice");

        Check(app, "the settings", stops, "ThemeChoice", "LanguageChoice", "SmoothScrollingSwitch", "ConfirmStopSwitch", "ExportSettingsButton", "CheckForUpdatesButton", "ReportProblemLink");
    }

    /// <param name="expected">
    /// Automation ids of controls the walk has to pass. An entry with several ids, separated by |,
    /// is a toolbar or a row of tabs: Tab stops at one of them, and the arrow keys go on to the others.
    /// </param>
    private static void Check(AppSession app, string page, List<FocusStop> stops, params string[] expected)
    {
        app.Log($"The focus on its way through {page}: {KeyboardWalk.Listed(stops)}");

        FocusStop[] unnamed = stops.Where(stop => stop.Name.Length == 0).ToArray();
        Assert.True(unnamed.Length == 0,
            $"On its way through {page} the focus stops at {unnamed.Length} element(s) a screen reader has no name for: {KeyboardWalk.Listed(unnamed)}{Environment.NewLine}The whole way: {KeyboardWalk.Listed(stops)}");

        string[] missed = expected.Where(entry => !entry.Split('|').Any(id => stops.Any(stop => stop.IsOrIsIn(id)))).ToArray();
        Assert.True(missed.Length == 0, $"The focus does not get to {string.Join(", ", missed)} on its way through {page}: {KeyboardWalk.Listed(stops)}");
    }
}
