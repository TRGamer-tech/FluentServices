using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using FlaUI.UIA3;

namespace FluentServices.UITests;

/// <summary>The published exe used the way a script uses it: no window, text as the answer, and an exit code.</summary>
public sealed class CommandLineTests : IDisposable
{
    private readonly WindowsServices _windows = new();

    public void Dispose() => _windows.Dispose();

    [Fact]
    public void List_PrintsTheServicesOfThisMachineAsJson()
    {
        string name = _windows.Create(new ServiceSetup("Is listed as JSON") { Start = "delayed-auto" });

        var (exitCode, output) = Run("--list");

        Assert.Equal(0, exitCode);
        using var json = JsonDocument.Parse(output);
        Assert.True(json.RootElement.GetArrayLength() > 50, "Windows has more services than that: " + output);
        JsonElement listed = json.RootElement.EnumerateArray().Single(service => service.GetProperty("Name").GetString() == name);
        Assert.Equal("Is listed as JSON", listed.GetProperty("DisplayName").GetString());
        Assert.Equal("Stopped", listed.GetProperty("State").GetString());
        Assert.Equal("AutomaticDelayed", listed.GetProperty("StartupType").GetString());
        Assert.Equal("LocalSystem", listed.GetProperty("Account").GetString());
    }

    [Fact]
    public void StartRestartAndStop_DoSo_ByEitherName()
    {
        string name = _windows.Create("Is told from a script");

        Assert.Equal((0, "Started: " + name), Answer("--start", name));
        Assert.Equal("RUNNING", WindowsServices.StateOf(name));
        Assert.Equal((0, "Restarted: " + name), Answer("--restart", "Is told from a script"));
        Assert.Equal("RUNNING", WindowsServices.StateOf(name));
        Assert.Equal((0, "Stopped: " + name), Answer("--stop", name));
        Assert.Equal("STOPPED", WindowsServices.StateOf(name));
    }

    /// <summary>A script has nobody to ask, so it has to say itself that others may go down as well.</summary>
    [Fact]
    public void Stop_LeavesAServiceThatOthersNeedAlone_UnlessItIsToldToIncludeThem()
    {
        string needed = _windows.Create("Is needed by a script");
        string needing = _windows.Create(new ServiceSetup("Needs what the script stops") { DependsOn = [needed] });
        WindowsServices.Start(needing);

        var (exitCode, output) = Run("--stop", needed);
        Assert.Equal(1, exitCode);
        Assert.Contains(needing, output);
        Assert.Equal("RUNNING", WindowsServices.StateOf(needed));

        Assert.Equal(0, Run("--stop", needed, "--with-dependents").ExitCode);
        Assert.Equal(("STOPPED", "STOPPED"), (WindowsServices.StateOf(needed), WindowsServices.StateOf(needing)));
    }

    [Fact]
    public void SetStartup_ChangesWhenWindowsStartsTheService()
    {
        string name = _windows.Create("Gets another startup type");

        Assert.Equal(0, Run("--set-startup", name, "delayed").ExitCode);
        Assert.Contains("AUTO_START  (DELAYED)", WindowsServices.SettingsOf(name));
        Assert.Equal(0, Run("--set-startup", name, "disabled").ExitCode);
        Assert.Contains("DISABLED", WindowsServices.SettingsOf(name));

        var (exitCode, output) = Run("--start", name);
        Assert.Equal(1, exitCode);
        Assert.Contains("(1058)", output);
    }

    /// <summary>
    /// The command line has no window, but it needs the app's texts all the same: the events in
    /// an exported history are named in words.
    /// </summary>
    [Fact]
    public void ExportHistory_WritesWhatBecameOfAServiceToACsvFile_WithTheEventsNamedInWords()
    {
        string name = _windows.Create("Has its history exported");
        WindowsServices.Start(name, Does.Crash);
        WindowsServices.WaitFor(name, "STOPPED");
        string file = Path.Combine(Path.GetTempPath(), "FsUiTests_" + Guid.NewGuid().ToString("N")[..8] + ".csv");
        try
        {
            // The log is a moment behind what happens.
            string answer = "", csv = "";
            bool exported = Retry.WhileFalse(() =>
            {
                (int exitCode, answer) = Run("--export-history", name, "--output", file);
                csv = exitCode == 0 ? File.ReadAllText(file) : "";
                return csv.Contains(",7034,") && csv.Contains(",Stopped unexpectedly,");
            }, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(1)).Success;

            Assert.True(exported, $"The command answered '{answer}' and the file held: {csv}");
            Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, File.ReadAllBytes(file).Take(3));
            Assert.Contains(name, answer);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void AServiceThatDoesNotExist_IsAFailure()
    {
        var (exitCode, output) = Run("--start", "FsTests_NoSuchService");

        Assert.Equal(1, exitCode);
        Assert.Contains("Service not found: FsTests_NoSuchService", output);
    }

    /// <summary>
    /// What the app starts as administrator for a single change: it has to do that and end while the
    /// app itself is running, without a window and without handing over to it. How it went is in
    /// the exit code: how many services failed, which was the first and the error of Windows.
    /// </summary>
    [Fact]
    public void TheCopyForASingleChange_CarriesItOut_WhileTheAppIsRunning()
    {
        string name = _windows.Create("Is changed by the other copy");
        using var app = AppSession.Launch("elevated-command");

        Assert.Equal((0, ""), Run("--elevated-command", $$"""{"Verb":"Start","Services":["{{name}}"]}"""));
        Assert.Equal("RUNNING", WindowsServices.StateOf(name));
        Assert.Equal((0, ""), Run("--elevated-command", $$"""{"Verb":"Configure","Services":["{{name}}"],"Startup":"Disabled"}"""));
        Assert.Contains("DISABLED", WindowsServices.SettingsOf(name));
        WindowsServices.Stop(name);

        Assert.Equal((1 << 24 | 1058, ""), Run("--elevated-command", $$"""{"Verb":"Start","Services":["{{name}}"]}"""));
        Assert.NotEqual(0, Run("--elevated-command", "nothing it understands").ExitCode);
        Assert.False(app.HasExited);
    }

    [Fact]
    public void ASwitchThatIsNotKnown_GetsTheUsageInsteadOfTheWindow()
    {
        var (exitCode, output) = Run("--frobnicate");

        Assert.Equal(2, exitCode);
        Assert.Contains("usage:", output);
    }

    /// <summary>
    /// An update the user put off stays downloaded in the installation's packages folder. The next
    /// start of the exe must not install it in place of the command it was started for, and must
    /// leave it there to be offered again.
    /// </summary>
    [Fact]
    public void AnUpdateThatWasPutOff_LeavesTheCommandToAnswer()
    {
        string root = Path.Combine(Path.GetTempPath(), "FsUiTests_" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            // What Velopack's installer leaves: the updater, the app in "current" with a manifest of
            // the installed release, and in "packages" what has been downloaded since.
            string app = Path.Combine(root, "current");
            CopyFolder(Path.GetDirectoryName(AppSession.ExePath)!, app);
            File.WriteAllText(Path.Combine(app, "sq.version"), Nuspec("1.0.0"));
            string update = Path.Combine(root, "packages", "FluentServices-99.0.0-full.nupkg");
            WritePackage(update, Nuspec("99.0.0"));
            // Velopack only starts the updater and leaves the rest to it; any program that ends by itself stands in.
            File.Copy(Path.Combine(Environment.SystemDirectory, "whoami.exe"), Path.Combine(root, "Update.exe"));

            var (exitCode, output) = RunExe(Path.Combine(app, "FluentServices.exe"), "--list");

            Assert.True(output.TrimStart().StartsWith('['), $"--list ended with exit code {exitCode} and wrote '{output}' instead of the services.");
            Assert.Equal(0, exitCode);
            Assert.True(File.Exists(update), "The downloaded update is gone, so it cannot be offered again.");
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private static string Nuspec(string version) =>
        $"""<?xml version="1.0" encoding="utf-8"?><package><metadata><id>FluentServices</id><version>{version}</version></metadata></package>""";

    private static void WritePackage(string path, string nuspec)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var package = ZipFile.Open(path, ZipArchiveMode.Create);
        using var writer = new StreamWriter(package.CreateEntry("FluentServices.nuspec").Open());
        writer.Write(nuspec);
    }

    private static void CopyFolder(string from, string to)
    {
        foreach (string file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            string copy = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy);
        }
    }

    /// <summary>
    /// The way a batch file keeps an answer. The app may borrow the console it was started from only
    /// where nobody takes its output, as Windows would turn that to the console otherwise.
    /// </summary>
    [Fact]
    public void InABatchFile_TheAnswerGoesWhereItIsSent_AndTheExitCodeIsThere()
    {
        string folder = Path.Combine(Path.GetTempPath(), "FsUiTests_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(folder);
        try
        {
            string script = Path.Combine(folder, "script.cmd"), file = Path.Combine(folder, "answer.txt"), piped = Path.Combine(folder, "piped.txt");
            File.WriteAllLines(script,
            [
                "@echo off",
                $"\"{AppSession.ExePath}\" --help > \"{file}\"",
                "if not %ERRORLEVEL% == 0 exit /b 11",
                $"\"{AppSession.ExePath}\" --help | find \"usage\" > \"{piped}\"",
                $"\"{AppSession.ExePath}\" --start FsTests_NoSuchService >> \"{file}\"",
                "exit /b %ERRORLEVEL%"
            ]);
            using var shell = Process.Start(new ProcessStartInfo("cmd.exe", ["/d", "/c", script]) { UseShellExecute = false, CreateNoWindow = true })!;
            Assert.True(shell.WaitForExit(TimeSpan.FromSeconds(60)), "The batch file did not come to an end.");

            Assert.Equal(1, shell.ExitCode);
            Assert.Contains("--set-startup", File.ReadAllText(file));
            Assert.Contains("Service not found: FsTests_NoSuchService", File.ReadAllText(file));
            Assert.Contains("usage", File.ReadAllText(piped));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>
    /// The app is a windowed program, and those have no console. Started from one, it has to
    /// borrow it, or its answer goes nowhere.
    /// </summary>
    [Fact]
    public void StartedFromAConsole_TheAnswerAppearsThere()
    {
        string title = "FsCli_" + Guid.NewGuid().ToString("N")[..8];

        // Started through the shell, so the console gets a window of its own: handed this
        // process's redirected output, it would write there instead. Which program shows that
        // window (the classic console host or Windows Terminal) is up to Windows.
        using var console = Process.Start(new ProcessStartInfo(
            "cmd.exe", $"/c \"title {title} & \"{AppSession.ExePath}\" --help & pause\"") { UseShellExecute = true })!;
        using var automation = new UIA3Automation();
        try
        {
            string text = "";
            bool shown = Retry.WhileFalse(() =>
            {
                text = ConsoleText(automation, title);
                return text.Contains("--list") && text.Contains("Exit code:");
            }, TimeSpan.FromSeconds(30), TimeSpan.FromMilliseconds(500)).Success;

            Assert.True(shown, "The console showed: " + text);
        }
        finally
        {
            // Ending cmd closes the classic console; a terminal window may have to be closed itself.
            console.Kill(entireProcessTree: true);
            ConsoleWindow(automation, title)?.Patterns.Window.PatternOrDefault?.Close();
        }
    }

    private static AutomationElement? ConsoleWindow(UIA3Automation automation, string title) =>
        automation.GetDesktop().FindAllChildren().FirstOrDefault(candidate => candidate.NameOrEmpty().Contains(title));

    // The text area is a direct child in the classic console and sits deeper in Windows Terminal.
    private static string ConsoleText(UIA3Automation automation, string title)
    {
        if (ConsoleWindow(automation, title) is not { } window) return "";
        foreach (AutomationElement element in AppSession.Walk(window))
        {
            try
            {
                if (element.Patterns.Text.PatternOrDefault?.DocumentRange.GetText(-1) is { Length: > 0 } text) return text;
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException)
            {
                // an element that went away while the window was being built
            }
        }
        return "";
    }

    private static (int ExitCode, string Output) Answer(params string[] arguments)
    {
        var (exitCode, output) = Run(arguments);
        return (exitCode, output.Trim());
    }

    private static (int ExitCode, string Output) Run(params string[] arguments) => RunExe(AppSession.ExePath, arguments);

    private static (int ExitCode, string Output) RunExe(string exe, params string[] arguments)
    {
        var startInfo = new ProcessStartInfo(exe) { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (string argument in arguments) startInfo.ArgumentList.Add(argument);

        using var process = Process.Start(startInfo)!;
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        if (!process.WaitForExit(TimeSpan.FromSeconds(60)))
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail($"'{string.Join(' ', arguments)}' did not end. A command must answer and exit, not open the window.");
        }
        return (process.ExitCode, output.Result);
    }
}
