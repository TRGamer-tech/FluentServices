using System.Drawing;
using System.Drawing.Imaging;
using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;

namespace FluentServices.UITests;

/// <summary>
/// The pictures of the README's "Screenshots" section: the app as it is, in English and in its
/// dark theme, in a window of 1280 by 800 pixels, with services that could be somebody's own (see
/// <see cref="DemoServices"/>). They are only taken when asked for, by setting FS_README_SCREENSHOTS
/// to 1. They go to the folder "readme" of the tests' artifacts, under the names they have in
/// Assets/, for someone to look at and to copy there.
/// </summary>
/// <remarks>
/// Every picture has an app of its own, so one that fails costs none of the others. What the
/// user in a picture would have done to get there is done with the mouse: an element that UI
/// Automation activates draws the frame of the keyboard focus around itself and brings up its
/// tooltip, which is not what someone who clicks gets to see.
/// </remarks>
public sealed class ReadmeScreenshotTests(DemoServices demo) : IClassFixture<DemoServices>
{
    private const string Request = "FS_README_SCREENSHOTS";

    private static readonly Size PictureSize = new(1280, 800);

    [SkippableFact]
    public void TheList_WithThePinnedServices()
    {
        using AppSession app = Open("overview", view: "Pinned");

        Go(app, "NavPinned", "Pinned");
        WaitForTheServices(app);
        Assert.Equal("Running", app.StateInList(DemoServices.Connection));
        Assert.Equal("Stopped", app.StateInList(DemoServices.PhotoSync));

        Save(app, "1-Overview");
    }

    [SkippableFact]
    public void TheDashboard_WithTheCrashInItsLog()
    {
        using AppSession app = Open("dashboard");
        Go(app, "NavDashboard", "Dashboard");
        app.Require("TotalFigure", 60000);
        Assert.True(app.Find(element => element.ControlType == ControlType.ListItem && element.Parent?.AutomationId == "PinnedList"
                                        && element.Name.StartsWith(DemoServices.PhotoSync + ", ", StringComparison.Ordinal), 30000) != null,
            "The dashboard does not list the pinned services.");
        Assert.True(app.Find(element => element.ControlType == ControlType.ListItem && element.Parent?.AutomationId == "DashboardLog"
                                        && element.Name.StartsWith(DemoServices.PhotoSync + ", Stopped with an error, ", StringComparison.Ordinal), 30000) != null,
            "The log does not show how the service ended.");

        Save(app, "2-Dashboard");
    }

    [SkippableFact]
    public void TheDetails_OfTheServiceWithSomethingToTell()
    {
        using AppSession app = Open("details", view: "Pinned");

        OpenDetails(app);
        Assert.True(app.Find(element => element.ControlType == ControlType.ListItem && element.Parent?.AutomationId == "DetailsHistory", 30000) != null,
            "The details do not show the history of the service.");

        Save(app, "3-Details");
    }

    /// <summary>The form is filled in for the picture and never saved.</summary>
    [SkippableFact]
    public void TheEditor_SetUpToRestartTheService()
    {
        using AppSession app = Open("editor", view: "Pinned");
        OpenDetails(app);
        app.Require("DetailsEditButton").Press();

        app.Require("EditorFirst", 20000).AsComboBox().Select(1); // nothing, restart the service, run a program, restart the computer
        app.Require("EditorSecond").AsComboBox().Select(1);
        app.Require("EditorLater").AsComboBox().Select(2);
        app.Require("EditorProgram").AsTextBox().Text = "\"C:\\Tools\\notify.exe\" \"Photo Sync is down\"";
        app.Require("EditorAlsoAfterErrors").AsCheckBox().Toggle();
        app.Require("EditorStartup").Focus(); // which takes the frame of the keyboard focus off the last box

        Save(app, "4-Startup-And-Recovery");
        app.Require("CloseButton").Press();
    }

    /// <summary>The question names what else would go down. It is answered with no.</summary>
    [SkippableFact]
    public void TheQuestion_BeforeAServiceThatOthersNeedIsRestarted()
    {
        using AppSession app = Open("dependents", view: "Pinned");
        WaitForTheServices(app);

        Click(() => app.FindByName("Restart " + DemoServices.Connection, ControlType.Button) ?? throw new InvalidOperationException("The row has no button for a restart."),
            () => app.Find("PrimaryButton", 5000) is not null, "A click on the button for a restart brought up no question.");
        Assert.Contains("Backup Agent", app.OpenDialogText());

        Save(app, "5-Restart");
        app.Require("CloseButton").Press();
    }

    [SkippableFact]
    public void TheListOfAllServices_Searched()
    {
        using AppSession app = Open("search");
        Go(app, "NavAll", "All Services");
        app.Require("SearchBox").TypeText("windows");
        Assert.True(AppSession.Eventually(() => app.StateInList("Windows Event Log") == "Running"), "The search does not find the event log.");

        Save(app, "6-Search");
    }

    [SkippableFact]
    public void TheSettings_FromTheTop()
    {
        using AppSession app = Open("settings");
        Go(app, "NavSettings", "Settings");
        Assert.Equal("Dark", app.Require("ThemeChoice", 30000).AsComboBox().SelectedItem?.Name);

        Save(app, "7-Settings");
    }

    /// <summary>Starts the app the way the pictures show it, with the demo services in place and pinned.</summary>
    /// <param name="picture">Names the folder for what the test saw, which every test leaves behind.</param>
    /// <param name="view">Which services the list begins with.</param>
    private AppSession Open(string picture, string view = "All")
    {
        Skip.IfNot(Environment.GetEnvironmentVariable(Request) == "1", $"The pictures of the README are only taken when {Request} is 1.");
        demo.Prepare();

        var app = AppSession.Launch("readme-" + picture, AppSession.FirstRunDone(
            ("Theme", "Dark"),
            ("WindowWidth", PictureSize.Width),
            ("WindowHeight", PictureSize.Height),
            ("PinnedServices", new JsonArray([.. DemoServices.Names.Select(name => (JsonNode?)name)])),
            ("LastView", view)));
        try
        {
            GiveThePictureSize(app);
            return app;
        }
        catch
        {
            // Keeps the app's logs and last screen, as the test's own using would have.
            app.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Makes what can be seen of the window as large as the pictures are to be. A window is given
    /// its size with the border that cannot be seen, which the pictures leave out.
    /// </summary>
    private static void GiveThePictureSize(AppSession app)
    {
        nint window = app.Window.Properties.NativeWindowHandle.Value;
        int dpi = TopLevelWindows.DpiOf(window);
        Assert.True(dpi == 96, $"The pictures of the README are taken at a display scale of 100 %; this display is at {dpi * 100 / 96} %.");

        Size border = app.Window.BoundingRectangle.Size - TopLevelWindows.FrameOf(window).Size;
        app.Resize(PictureSize.Width + border.Width, PictureSize.Height + border.Height);

        Size seen = TopLevelWindows.FrameOf(window).Size;
        Assert.True(seen == PictureSize,
            $"The window is {seen.Width} by {seen.Height} pixels instead of {PictureSize.Width} by {PictureSize.Height}; the screen has {app.Screen.Width} by {app.Screen.Height}.");
    }

    /// <summary>
    /// Clicks with the mouse, again if need be, until the click has done what it is for. On the
    /// build machines a click now and then does not arrive.
    /// </summary>
    /// <param name="target">Finds what to click, anew for every click.</param>
    /// <param name="hasWorked">Whether the click has had its effect. It is asked right after a click, so it waits a moment for the effect itself.</param>
    private static void Click(Func<AutomationElement> target, Func<bool> hasWorked, string otherwise)
    {
        target().Click();
        Assert.True(AppSession.Eventually(() =>
        {
            if (hasWorked()) return true;
            target().Click();
            return false;
        }, seconds: 60), otherwise);
    }

    /// <summary>Goes to a page the way a user with a mouse does, and waits for it to open under its heading.</summary>
    private static void Go(AppSession app, string paneEntry, string heading) =>
        Click(() => app.Require(paneEntry, 30000),
            () => app.Find(element => element.AutomationId == "PageTitle" && element.Name == heading, 5000) != null,
            $"The heading is not '{heading}' after a click on {paneEntry}.");

    private static void OpenDetails(AppSession app)
    {
        WaitForTheServices(app);
        // The dialog is given time to open: a second click would go to whatever it has where the row was.
        Click(() => Row(app, DemoServices.PhotoSync), () => app.Find("DetailsEditButton", 10000) is not null, "A click on the service did not show its details.");
    }

    private static AutomationElement Row(AppSession app, string displayName) =>
        app.Find(AppSession.IsRowOf(displayName), 30000) ?? throw new InvalidOperationException($"The service '{displayName}' is not in the list.");

    private static void WaitForTheServices(AppSession app)
    {
        foreach (string service in DemoServices.DisplayNames) Row(app, service);
    }

    /// <summary>
    /// Takes the picture of the window as it is now, once the pointer is out of the way and what
    /// it left behind has gone.
    /// </summary>
    private static void Save(AppSession app, string name)
    {
        nint window = app.Window.Properties.NativeWindowHandle.Value;
        Rectangle frame = TopLevelWindows.FrameOf(window);

        // On the title bar the pointer is over nothing that lights up under it or has a tooltip to show.
        Mouse.Position = new Point(frame.Left + frame.Width / 2, frame.Top + 10);
        Assert.True(AppSession.Eventually(() => !AppSession.Walk(app.Window).Any(element => element.Is(ControlType.ToolTip))),
            "A tooltip stays open over the window.");
        Thread.Sleep(1000); // what the pointer was over fades back, and a dialog that has just opened comes to rest

        // Behind a window of another program, the app's would have a faded title bar and a plain colour in place of Mica.
        app.Window.WaitForTheForeground();

        string folder = Path.Combine(Path.GetDirectoryName(app.ArtifactsDir)!, "readme");
        Directory.CreateDirectory(folder);
        using Bitmap picture = WindowPicture.Take(window);
        picture.Save(Path.Combine(folder, name + ".png"), ImageFormat.Png);
    }
}
