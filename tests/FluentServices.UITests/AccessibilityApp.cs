using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;

namespace FluentServices.UITests;

/// <summary>
/// The app as the accessibility tests look at it, started once for all of them: they change
/// nothing, and starting the app for every page and dialog would take longer than looking at
/// them does. Windows has two services of theirs: one that runs, and one that needs it, should be
/// running and has crashed.
/// </summary>
public sealed class AccessibilityApp : IDisposable
{
    public const string Collection = "Accessibility";

    /// <summary>A service that runs and can be paused.</summary>
    public const string Runs = "Seen by all: one that runs";

    /// <summary>A service that starts with Windows and has crashed. What Windows does about failures is set in every detail.</summary>
    public const string IsDown = "Seen by all: one that is down";

    private readonly WindowsServices _windows = new();

    public AccessibilityApp()
    {
        try
        {
            string runs = _windows.Create(new ServiceSetup(Runs) { Description = "Keeps an eye on the backups.", Told = [Does.Pause] });
            string isDown = _windows.Create(new ServiceSetup(IsDown) { Description = "Copies the photos to the server.", Start = "delayed-auto", DependsOn = [runs] });
            WindowsServices.Start(isDown, Does.Crash); // Windows starts the other one for it.
            WindowsServices.WaitFor(isDown, "STOPPED");
            WindowsServices.SetRecovery(isDown);

            App = AppSession.Launch("accessibility", AppSession.FirstRunDone(("PinnedServices", new JsonArray(runs, isDown))));

            // A scan judges what shows, so a taller window means fewer scans of a long page. On a
            // screen the window already fills, it stays as it is.
            int tallest = App.Screen.Height - 80;
            if (tallest > App.Window.BoundingRectangle.Height) App.Resize(App.Window.BoundingRectangle.Width, tallest);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public AppSession App { get; }

    /// <summary>Shows a page through its entry in the navigation pane, unless it is showing already, and waits for its heading.</summary>
    public AppSession Show(string navigationItem, string heading)
    {
        if (App.HasExited) throw new InvalidOperationException("The app has ended, in this test or in one before it.");

        if (App.Find("PageTitle", 2000)?.NameOrEmpty() != heading) App.Require(navigationItem).Press();
        if (App.Find(element => element.AutomationId == "PageTitle" && element.Name == heading, 30000) is null)
            throw new InvalidOperationException($"The page '{heading}' did not open.");
        return App;
    }

    /// <summary>Shows the list with the two services of these tests and none of the computer's own.</summary>
    public AppSession ShowServices()
    {
        Show("NavAll", "All Services");
        if (!ListsTheTwoServices()) App.Require("SearchBox").TypeText("Seen by all");
        if (!AppSession.Eventually(ListsTheTwoServices)) throw new InvalidOperationException("The list does not show the two services of the accessibility tests.");
        return App;
    }

    /// <summary>
    /// Closes the dialog a test has open, through the button every dialog of the app has for
    /// leaving it without doing anything. A dialog left open would fail every test after it.
    /// </summary>
    public void CloseDialogs()
    {
        for (int closed = 0; closed < 3 && !App.HasExited && App.Find("ContentScrollViewer", 0)?.Parent is { } dialog; closed++)
        {
            dialog.FindAllChildren().FirstOrDefault(child => child.Properties.AutomationId.ValueOrDefault == "CloseButton")?.Press();
            AppSession.Eventually(() => App.Find("ContentScrollViewer", 0) is null, seconds: 5);
        }
    }

    public void Dispose()
    {
        try
        {
            App?.Dispose();
        }
        finally
        {
            _windows.Dispose();
        }
    }

    private bool ListsTheTwoServices() =>
        AppSession.Walk(App.Require("ServiceList"))
            .Where(element => element.Is(ControlType.ListItem))
            .Select(element => element.NameOrEmpty())
            .Order(StringComparer.Ordinal)
            .SequenceEqual([IsDown + ", Stopped", Runs + ", Running"]);
}

[CollectionDefinition(AccessibilityApp.Collection)]
public sealed class AccessibilityCollection : ICollectionFixture<AccessibilityApp>;
