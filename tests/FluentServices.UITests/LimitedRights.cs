using System.Diagnostics;
using FlaUI.Core.Tools;
using Microsoft.Win32;

namespace FluentServices.UITests;

/// <summary>
/// Starts the app without administrator rights, which the tests themselves have: with the rights
/// that the programs of an administrator get as long as they do not ask for more, and that nearly
/// every user of the app has it running with. Task Scheduler hands those out.
/// </summary>
internal static class LimitedRights
{
    private const string Policies = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System";

    /// <summary>
    /// Skips the test where Windows makes no difference between the two, or where it would ask
    /// before it hands out administrator rights: nobody is there to answer.
    /// </summary>
    public static void SkipUnlessWindowsGrantsMoreWithoutAsking()
    {
        using RegistryKey? policies = Registry.LocalMachine.OpenSubKey(Policies);
        Skip.If(policies?.GetValue("EnableLUA") is 0, "User Account Control is switched off here, so every program of an administrator has all rights.");
        Skip.IfNot(policies?.GetValue("ConsentPromptBehaviorAdmin") is 0,
            $@"Windows asks here before it grants administrator rights. Set ConsentPromptBehaviorAdmin in HKLM\{Policies} to 0 on a build machine to let it grant them right away.");
    }

    /// <summary>Starts the app with its window.</summary>
    /// <param name="folder">The app's data folder, where the script for the start goes as well.</param>
    /// <returns>The number of its process.</returns>
    public static int StartApp(string exe, string dataFolderVariable, string folder)
    {
        RunScript(folder, $"set {dataFolderVariable}={folder}", $"start \"\" \"{exe}\"");
        int process = 0;
        bool started = Retry.WhileFalse(() =>
        {
            process = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)).FirstOrDefault()?.Id ?? 0;
            return process != 0;
        }, TimeSpan.FromSeconds(30), TimeSpan.FromMilliseconds(100)).Success;
        return started ? process : throw new InvalidOperationException("Task Scheduler did not start the app within half a minute.");
    }

    /// <summary>Runs the app for one command and waits for its answer.</summary>
    public static (int ExitCode, string Output) RunCommand(string exe, params string[] arguments)
    {
        string folder = Path.Combine(Path.GetTempPath(), "FsUiTests_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(folder);
        try
        {
            string output = Path.Combine(folder, "output.txt"), done = Path.Combine(folder, "done.txt");
            // A batch file waits for a windowed program. The second file only gets its name once it is complete.
            RunScript(folder, $"\"{exe}\" {string.Join(' ', arguments)} > \"{output}\"", $"echo %ERRORLEVEL%> \"{done}.part\"", $"move \"{done}.part\" \"{done}\" > nul");
            if (!Retry.WhileFalse(() => File.Exists(done), TimeSpan.FromSeconds(60), TimeSpan.FromMilliseconds(200)).Success)
                throw new InvalidOperationException($"'{string.Join(' ', arguments)}' was not answered within a minute.");
            return (int.Parse(File.ReadAllText(done)), File.ReadAllText(output));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static void RunScript(string folder, params string[] lines)
    {
        string script = Path.Combine(folder, "start.cmd"), task = "FsUiTests_" + Guid.NewGuid().ToString("N")[..8];
        File.WriteAllLines(script, ["@echo off", .. lines]);
        // For the user who is signed in and only then, which takes no password. The time is for the form: it is started by hand.
        Schtasks("/Create", "/TN", task, "/TR", $"\"{script}\"", "/SC", "ONCE", "/ST", "00:00", "/RL", "LIMITED", "/IT", "/F");
        try
        {
            Schtasks("/Run", "/TN", task);
        }
        finally
        {
            Schtasks("/Delete", "/TN", task, "/F"); // what it has started runs on
        }
    }

    private static void Schtasks(params string[] arguments)
    {
        using var process = Process.Start(new ProcessStartInfo("schtasks.exe", arguments)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        })!;
        Task<string> error = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0) throw new InvalidOperationException($"schtasks {string.Join(' ', arguments)} failed: {error.Result}{output}");
    }
}
