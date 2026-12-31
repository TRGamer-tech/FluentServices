using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;

namespace FluentServices.UITests;

/// <summary>
/// The dialogs of the app, checked against the accessibility rules of Axe.Windows the way
/// <see cref="PageAccessibilityTests"/> checks the pages. Every dialog is left through the button
/// that does nothing: no service is changed, started or stopped.
/// </summary>
[Collection(AccessibilityApp.Collection)]
public sealed class DialogAccessibilityTests(AccessibilityApp shared) : IDisposable
{
    // Also after a test that failed before it got that far: its dialog would be in the way of every test after it.
    public void Dispose() => shared.CloseDialogs();

    [Fact]
    public void TheDetailsOfAService_WithItsHistory_BreakNoAccessibilityRule()
    {
        AppSession app = shared.ShowServices();
        app.OpenDetails(AccessibilityApp.IsDown);
        Assert.True(app.Find(element => element.Is(ControlType.ListItem) && element.Parent?.AutomationId == "DetailsHistory", 20000) != null,
            "The history does not show what became of the service.");

        AccessibilityScan.AssertNothingFound("The details of a service", app.ScanPageByPage(WindowPart.Dialog, "details", "DetailsScroller"));
    }

    [Fact]
    public void TheEditor_WithEveryField_BreaksNoAccessibilityRule()
    {
        AppSession app = shared.ShowServices();
        app.OpenEditor(AccessibilityApp.IsDown);
        // The service is restarted after a failure, and a program is run: both have a field that only then shows.
        app.Require("EditorRestartDelay");
        app.Require("EditorProgram");

        AccessibilityScan.AssertNothingFound("The editor", app.ScanPageByPage(WindowPart.Dialog, "editor", "EditorScroller"));
    }

    [Fact]
    public void TheEditor_SayingWhatIsMissing_BreaksNoAccessibilityRule()
    {
        AppSession app = shared.ShowServices();
        app.OpenEditor(AccessibilityApp.IsDown);
        app.Require("EditorProgram").AsTextBox().Text = "";
        app.Require("PrimaryButton").AsButton().Invoke();
        app.Require("EditorProblem", 10000);

        AccessibilityScan.AssertNothingFound("The editor with a problem", app.ScanPageByPage(WindowPart.Dialog, "editor-problem", "EditorScroller"));
    }

    [Fact]
    public void TheOverviewOfTheShortcuts_BreaksNoAccessibilityRule()
    {
        AppSession app = shared.ShowServices();
        app.ToolbarButton("ShortcutsButton").Press();
        Assert.True(app.Find(element => element.Name == "Ctrl+Enter", 10000) != null, "The overview of the shortcuts did not open.");

        AccessibilityScan.AssertNothingFound("The overview of the shortcuts", app.ScanPageByPage(WindowPart.Dialog, "shortcuts", MessageScroller));
    }

    [Fact]
    public void TheWelcomeTour_BreaksNoAccessibilityRule()
    {
        AppSession app = OpenTour();

        AccessibilityScan.AssertNothingFound("The welcome tour", app.ScanPageByPage(WindowPart.Dialog, "tour", MessageScroller));
    }

    /// <summary>
    /// The focus stays on the button that moves on, which reads the same on every slide but the
    /// last. A screen reader is told what the new slide says, or it would say nothing.
    /// </summary>
    [Fact]
    public void MovingOnInTheWelcomeTour_TellsAScreenReaderWhatTheNewSlideSays()
    {
        AppSession app = OpenTour();
        string? said = null;
        using var listening = app.Require("TourPager").RegisterNotificationEvent(TreeScope.Element, (_, _, _, text, _) => Volatile.Write(ref said, text));

        app.Require("SecondaryButton").Press();

        Assert.True(AppSession.Eventually(() => Volatile.Read(ref said) is not null, seconds: 10), "The slide changed without a screen reader being told.");
        // The other slides are there too, but hidden from automation.
        string shown = app.Find(element => element.AutomationId == "TourSlideBody" && element.Properties.IsContentElement.ValueOrDefault)?.Name ?? "";
        Assert.True(shown.Length > 0, "The tour shows no slide.");
        Assert.Contains(shown, Volatile.Read(ref said));
    }

    /// <summary>The notes come from GitHub. Without them the app says so in a message, and there is nothing to look at.</summary>
    [SkippableFact]
    public void TheReleaseNotes_BreakNoAccessibilityRule_AndCanBeScrolledWithTheKeyboard()
    {
        AppSession app = shared.Show("NavSettings", "Settings");
        app.Require("ReleaseNotesLink", 30000).Press();
        AutomationElement dialog = app.Find(MessageScroller, 30000)?.Parent
                                   ?? throw new InvalidOperationException("Neither the release notes nor a message about them came up.");
        AutomationElement? notes = app.Find("NotesScroller", 1500);
        Skip.If(notes is null, $"There are no release notes to look at. The app says: {AppSession.TextIn(dialog)}");

        Assert.True(notes!.Properties.IsKeyboardFocusable.ValueOrDefault, "The notes cannot take the focus, so they cannot be scrolled with the keyboard.");
        AccessibilityScan.AssertNothingFound("The release notes", app.ScanPageByPage(WindowPart.Dialog, "release-notes", "NotesScroller"));
    }

    /// <summary>The service runs and nothing that runs needs it, so this is the question of the setting.</summary>
    [Fact]
    public void TheQuestionBeforeAServiceIsStopped_BreaksNoAccessibilityRule()
    {
        AppSession app = shared.ShowServices();
        app.PressInRow("Stop " + AccessibilityApp.Runs);
        app.Require("PrimaryButton", 20000);

        AccessibilityScan.AssertNothingFound("The question before a service is stopped", app.ScanPageByPage(WindowPart.Dialog, "confirmation", MessageScroller));
    }

    /// <summary>A file that is no settings file is not imported, and the app says so.</summary>
    [Fact]
    public void AnErrorMessage_BreaksNoAccessibilityRule()
    {
        AppSession app = shared.Show("NavSettings", "Settings");
        string file = Path.Combine(app.DataDir, "no-settings.json");
        File.WriteAllText(file, "this is not a settings file");
        app.Require("ImportSettingsButton", 30000).PressWithKeyboard();
        app.ChooseFile(file);
        app.Require(MessageScroller, 20000);

        AccessibilityScan.AssertNothingFound("An error message", app.ScanPageByPage(WindowPart.Dialog, "error-message", MessageScroller));
    }

    /// <summary>
    /// What holds the title and the content of a dialog, a part of every dialog. It is a scroll viewer
    /// that never scrolls: content that can get too long for the window brings one of its own.
    /// </summary>
    private const string MessageScroller = "ContentScrollViewer";

    private AppSession OpenTour()
    {
        AppSession app = shared.Show("NavSettings", "Settings");
        app.Require("WelcomeTourLink", 30000).Press();
        app.Require("TourPager", 10000);
        return app;
    }
}
