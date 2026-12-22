using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;

namespace FluentServices.UITests;

/// <summary>
/// Every page of the app, and the navigation pane beside them, checked against the accessibility
/// rules of Axe.Windows. A scan judges what is in view, so a page that scrolls is scanned one
/// screenful after the other. A test that fails lists what was found, and every scan leaves a
/// file for Accessibility Insights for Windows in the artifacts.
/// </summary>
[Collection(AccessibilityApp.Collection)]
public sealed class PageAccessibilityTests(AccessibilityApp shared)
{
    [Fact]
    public void TheList_WithServicesInIt_BreaksNoAccessibilityRule()
    {
        AppSession app = shared.ShowServices();

        AccessibilityScan.AssertNothingFound("The list", app.Scan(WindowPart.Page, "services"));
    }

    [Fact]
    public void TheList_WithSeveralServicesSelected_BreaksNoAccessibilityRule()
    {
        AppSession app = shared.ShowServices();
        ToggleBoth();
        try
        {
            app.Require("BatchStartButton");

            AccessibilityScan.AssertNothingFound("The list with several services selected", app.Scan(WindowPart.Page, "selection"));
        }
        finally
        {
            ToggleBoth();
        }

        void ToggleBoth()
        {
            foreach (string service in new[] { AccessibilityApp.Runs, AccessibilityApp.IsDown }) app.FindByName("Select " + service, ControlType.CheckBox)!.AsCheckBox().Toggle();
        }
    }

    [Fact]
    public void TheListWithoutAnything_BreaksNoAccessibilityRule()
    {
        AppSession app = shared.ShowServices();
        app.Require("SearchBox").TypeText("no service is called so");
        Assert.True(AppSession.Eventually(() => app.Find("EmptyText", 500) is { IsOffscreen: false }), "The list does not say that it is empty.");

        AccessibilityScan.AssertNothingFound("The empty list", app.Scan(WindowPart.Page, "nothing"));
    }

    [Fact]
    public void TheDashboard_BreaksNoAccessibilityRule()
    {
        AppSession app = shared.Show("NavDashboard", "Dashboard");
        app.Require("TotalFigure", 30000);
        // The crash of the service that is down; the log is a moment behind what happens.
        app.Find(element => element.Is(ControlType.ListItem) && element.Parent?.AutomationId == "DashboardLog", 20000);

        AccessibilityScan.AssertNothingFound("The dashboard", app.ScanPageByPage(WindowPart.Page, "dashboard", "DashboardScroller"));
    }

    /// <summary>The badge of the state is a picture, and a service changes its state while nobody touches the row.</summary>
    [Fact]
    public void TheStateOfAService_IsPartOfWhatAScreenReaderSaysForItsRow()
    {
        AppSession app = shared.ShowServices();

        Assert.Equal("Running", app.StateInList(AccessibilityApp.Runs));
        Assert.Equal("Stopped", app.StateInList(AccessibilityApp.IsDown));
    }

    [Fact]
    public void TheSettings_WithEveryExpanderOpen_BreakNoAccessibilityRule()
    {
        AppSession app = shared.Show("NavSettings", "Settings");
        app.Require("ThemeChoice", 30000);
        app.Expand("LoggingExpander");

        AccessibilityScan.AssertNothingFound("The settings", app.ScanPageByPage(WindowPart.Page, "settings", "SettingsScroller"));
    }

    [Fact]
    public void TheNavigationPane_Open_BreaksNoAccessibilityRule()
    {
        AppSession app = shared.ShowServices();
        Assert.True(PaneIsOpen(app), "The navigation pane is not open, in a window wide enough for it.");

        AccessibilityScan.AssertNothingFound("The window around the pages, with the navigation pane open", app.Scan(WindowPart.Frame, "pane-open"));
    }

    [Fact]
    public void TheNavigationPane_FoldedToIcons_BreaksNoAccessibilityRule()
    {
        AppSession app = shared.ShowServices();
        app.Require("TogglePaneButton").Press();
        try
        {
            Assert.True(AppSession.Eventually(() => !PaneIsOpen(app), seconds: 10), "The navigation pane did not fold to icons.");

            AccessibilityScan.AssertNothingFound("The window around the pages, with the navigation pane folded to icons", app.Scan(WindowPart.Frame, "pane-folded"));
        }
        finally
        {
            app.Require("TogglePaneButton").Press();
        }
    }

    // Folded, an entry is as wide as its icon needs.
    private static bool PaneIsOpen(AppSession app) => app.Require("NavAll").BoundingRectangle.Width > 200;
}
