using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;

namespace FluentServices.UITests;

/// <summary>
/// The app without administrator rights, as it usually runs. Every other test has them, as it could
/// not make a service otherwise, and an app it starts gets them as well.
/// </summary>
public sealed class ElevationTests : IDisposable
{
    private readonly WindowsServices _windows = new();

    public void Dispose() => _windows.Dispose();

    /// <summary>
    /// The app itself cannot do any of this. Each change is carried out by a copy that Windows
    /// starts as administrator, and what came of it is back in the app, a failure included.
    /// </summary>
    [SkippableFact]
    public void AChange_IsCarriedOutWithTheRightsForIt_AndTheAppGetsToKnowHowItWent()
    {
        LimitedRights.SkipUnlessWindowsGrantsMoreWithoutAsking();
        string name = _windows.Create("Needs an administrator");
        string dependent = _windows.Create(new ServiceSetup("Depends on the administrator") { DependsOn = [name] });
        _windows.Create(new ServiceSetup("Fails for everybody") { Told = [Does.FailToStart(error: 2)] });
        using var app = AppSession.LaunchWithLimitedRights("limited-rights");
        app.Require("MoreButton").Press();
        Assert.True(app.Find("RestartElevatedButton", 10000) != null, "The app does not offer to restart as administrator, so it seems to run as one.");
        app.Snapshot("menu");
        app.Require("MoreButton").Press();

        app.SearchService("Needs an administrator");
        app.PressInRow("Start Needs an administrator");
        Assert.True(AppSession.Eventually(() => WindowsServices.StateOf(name) == "RUNNING", 40), "The service was not started. " + app.OpenDialogText());
        Assert.True(AppSession.Eventually(() => app.StateInList("Needs an administrator") == "Running"), "The list does not say that the service runs.");
        app.Snapshot("started");

        WindowsServices.Start(dependent);
        app.PressInRow("Stop Needs an administrator");
        app.Require("PrimaryButton");
        Assert.Contains("Depends on the administrator", app.OpenDialogText());
        app.Require("PrimaryButton").AsButton().Invoke();
        Assert.True(AppSession.Eventually(() => WindowsServices.StateOf(name) == "STOPPED", 40), "The service was not stopped. " + app.OpenDialogText());
        Assert.Equal("STOPPED", WindowsServices.StateOf(dependent));

        Assert.True(AppSession.Eventually(() => app.FindByName("Start Needs an administrator", ControlType.Button) is { IsEnabled: true }), "The row stayed busy.");
        app.OpenEditor("Needs an administrator");
        app.Require("EditorStartup").AsComboBox().Select(1);
        app.Require("EditorFirst").AsComboBox().Select(1);
        app.Require("PrimaryButton").AsButton().Invoke();
        Assert.True(AppSession.Eventually(() => app.Find("EditorStartup", 500) is null, 40), "The editor did not close.");
        Assert.Contains("AUTO_START  (DELAYED)", WindowsServices.SettingsOf(name));
        Assert.Contains("RESTART -- Delay = 60000 milliseconds", WindowsServices.RecoveryOf(name));

        app.SearchService("Fails for everybody");
        app.PressInRow("Start Fails for everybody");
        Assert.True(app.Find("CloseButton", 40000) != null, "The app does not say that the service did not start.");
        app.Snapshot("failure");
        Assert.Contains("cannot find the file", app.OpenDialogText());
        app.Require("CloseButton").Press();
    }

    /// <summary>What everybody may see, and what the command line says about the rest instead of asking.</summary>
    [SkippableFact]
    public void TheCommandLine_ReadsEverythingWithoutTheRights_AndSaysWhenItNeedsThem()
    {
        LimitedRights.SkipUnlessWindowsGrantsMoreWithoutAsking();
        string name = _windows.Create("Is only looked at");

        var (listed, services) = LimitedRights.RunCommand(AppSession.ExePath, "--list");
        Assert.Equal(0, listed);
        using var json = System.Text.Json.JsonDocument.Parse(services);
        Assert.True(json.RootElement.GetArrayLength() > 50, "Windows has more services than that: " + services);
        System.Text.Json.JsonElement service = json.RootElement.EnumerateArray().Single(service => service.GetProperty("Name").GetString() == name);
        Assert.Equal("Manual", service.GetProperty("StartupType").GetString());

        var (started, answer) = LimitedRights.RunCommand(AppSession.ExePath, "--start", name);
        Assert.Equal(1, started);
        Assert.Contains($"Access denied: {name}. Run the command as administrator.", answer);
        Assert.Equal("STOPPED", WindowsServices.StateOf(name));
    }
}
