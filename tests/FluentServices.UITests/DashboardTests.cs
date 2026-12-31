using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Tools;

namespace FluentServices.UITests;

/// <summary>The dashboard: that it follows what happens to services while it is open, and where its entries lead.</summary>
public sealed class DashboardTests : IDisposable
{
    private readonly WindowsServices _windows = new();

    public void Dispose() => _windows.Dispose();

    [Fact]
    public void TheDashboard_OpensUnderItsHeading_AndCountsAServiceMadeWhileItIsOpen()
    {
        using var app = AppSession.Launch("dashboard-counts");

        app.Require("NavDashboard").Press();

        Assert.True(app.Find(e => e.AutomationId == "PageTitle" && e.Name == "Dashboard", 30000) != null, "The dashboard did not open under its heading.");
        int before = Total(app, 30000);
        app.Snapshot("opened");
        Assert.True(before > 50, $"The dashboard counts {before} services.");

        _windows.Create("Is counted");

        bool counted = Retry.WhileFalse(() => Total(app) > before, TimeSpan.FromSeconds(30), TimeSpan.FromMilliseconds(500), ignoreException: true).Success;
        app.Snapshot("counted");
        Assert.True(counted, $"The dashboard still counts {Total(app)} services after one was added to {before}.");
    }

    [Fact]
    public void AServiceThatCrashed_IsInTheLog_AndItsEntryLeadsToTheServiceInTheList()
    {
        string name = _windows.Create("Is in the log");
        using var app = AppSession.Launch("dashboard-log");
        app.Require("NavDashboard").Press();
        app.Require("DashboardLog", 30000);

        WindowsServices.Start(name, Does.Crash);

        // An entry is named after its service and what happened to it. The log is a moment behind.
        AutomationElement? entry = app.Find(e => e.ControlType == ControlType.ListItem && e.Name.StartsWith("Is in the log, Stopped unexpectedly, ", StringComparison.Ordinal), 60000);
        app.Snapshot("logged");
        Assert.True(entry != null, "The crash of the service did not appear in the dashboard's log.");
        ScrollToAndClick(app, entry);

        AssertTheListShows(app, "Is in the log", page: "All Services");
    }

    /// <summary>
    /// The list was about the pinned services last. Of the services on the dashboard, it can go on
    /// being about them for one that is pinned; for another it has to show all.
    /// </summary>
    [Fact]
    public void AServiceOfTheLists_IsShownInTheList_WhateverThatWasAboutLast()
    {
        string pinned = _windows.Create(new ServiceSetup("Is pinned here") { Start = "auto", HasRun = true });
        _windows.Create(new ServiceSetup("Aaa should be running") { Start = "auto", HasRun = true });
        using var app = AppSession.Launch("dashboard-lists", AppSession.FirstRunDone(("PinnedServices", new JsonArray(pinned)), ("LastView", "Pinned")));
        Assert.True(app.Find(AppSession.IsRowOf("Is pinned here"), 20000) != null, "The list does not begin with the pinned services.");

        app.Require("NavDashboard").Press();
        AutomationElement ofThePinned = app.Find(InList("PinnedList", "Is pinned here"), 60000) ?? throw new InvalidOperationException("The dashboard does not list the pinned service.");
        app.Snapshot("lists");
        ScrollToAndClick(app, ofThePinned);
        AssertTheListShows(app, "Is pinned here", page: "Pinned");

        app.Require("NavDashboard").Press();
        AutomationElement notRunning = app.Find(InList("NotRunningList", "Aaa should be running"), 60000) ?? throw new InvalidOperationException("The dashboard does not list the service that should be running.");
        ScrollToAndClick(app, notRunning);
        AssertTheListShows(app, "Aaa should be running", page: "All Services");
    }

    private static Func<AutomationElement, bool> InList(string list, string displayName) => element =>
        element.ControlType == ControlType.ListItem && element.Parent?.AutomationId == list && element.Name.StartsWith(displayName + ", ", StringComparison.Ordinal);

    private static void AssertTheListShows(AppSession app, string displayName, string page)
    {
        Assert.True(app.Find(e => e.AutomationId == "PageTitle" && e.Name == page, 20000) != null, $"The entry did not lead to the list under the heading '{page}', but to '{app.Find("PageTitle", 0)?.Name}'.");
        AutomationElement? row = app.Find(AppSession.IsRowOf(displayName), 20000);
        app.Snapshot("service-list");
        Assert.True(row != null && row.Patterns.SelectionItem.Pattern.IsSelected.Value, "The list does not show the service as selected.");
        Assert.True(AppSession.Eventually(() => row.Properties.HasKeyboardFocus.Value, 5), "The keyboard stayed behind: the keys of the list do nothing for the service it shows.");
    }

    /// <summary>
    /// Clicks an entry of one of the page's lists. The page scrolls, so it is scrolled until the
    /// whole entry is in view.
    /// </summary>
    private static void ScrollToAndClick(AppSession app, AutomationElement entry)
    {
        AutomationElement page = app.Require("DashboardScroller");
        bool inView = Retry.WhileFalse(() =>
        {
            if (!entry.IsOffscreen && entry.BoundingRectangle.Bottom < page.BoundingRectangle.Bottom) return true;
            page.Patterns.Scroll.Pattern.Scroll(ScrollAmount.NoAmount, ScrollAmount.SmallIncrement);
            return false;
        }, TimeSpan.FromSeconds(30), TimeSpan.FromMilliseconds(100), ignoreException: true).Success;
        app.Snapshot("in-view");
        Assert.True(inView, "The entry could not be scrolled into view.");

        // The window of another program that comes in front right now takes the click. Then the dashboard is still there, and it is clicked again.
        for (int attempt = 0; attempt < 3; attempt++)
        {
            entry.WaitForTheForeground();
            entry.Click();
            if (AppSession.Eventually(() => app.Find("DashboardScroller", 0) == null, seconds: 5)) return;
        }
    }

    private static int Total(AppSession app, int timeoutMs = 5000) => int.Parse(app.Require("TotalFigure", timeoutMs).Name);
}
