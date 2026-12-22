using System.Diagnostics;
using FlaUI.Core.Tools;
using Microsoft.Win32;

namespace FluentServices.UITests;

/// <summary>
/// An administrator of this computer whose programs run without administrator rights as long as
/// they do not ask for them: that is how nearly every user of the app has it running. The tests
/// themselves have the rights all the time, and on a build machine they belong to the one account
/// that Windows never takes them from. So this makes an account of its own, and removes it again.
/// </summary>
internal sealed class LimitedRights : IDisposable
{
    /// <summary>
    /// Set to 1 where the tests may make an account, a second administrator: nothing to a build
    /// machine that is thrown away afterwards, too much for anybody's own computer.
    /// </summary>
    private const string MakeAccountVariable = "FS_UI_MAKE_ACCOUNT";

    private const string Policies = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System";

    private readonly string _account = "FsTests" + Guid.NewGuid().ToString("N")[..8];

    /// <summary>14 characters: net.exe asks back about a longer one, for the sake of computers older than Windows 2000.</summary>
    private readonly string _password = "Aa1!" + Guid.NewGuid().ToString("N")[..10];

    /// <summary>Skips the test where it cannot be tried.</summary>
    public LimitedRights()
    {
        Skip.IfNot(Environment.GetEnvironmentVariable(MakeAccountVariable) == "1",
            $"This test makes an account with administrator rights for its duration. Set {MakeAccountVariable}=1 to let it, on a build machine.");
        using RegistryKey? policies = Registry.LocalMachine.OpenSubKey(Policies);
        Skip.If(policies?.GetValue("EnableLUA") is 0, "User Account Control is switched off here, so every program of an administrator has all rights.");
        Skip.IfNot(policies?.GetValue("ConsentPromptBehaviorAdmin") is 0,
            $@"Windows asks here before it grants administrator rights, and nobody is there to answer. Set ConsentPromptBehaviorAdmin in HKLM\{Policies} to 0 to let it grant them right away.");

        Run("net.exe", "user", _account, _password, "/add");
        // By its number, as the name of the group is another one in every language of Windows.
        Run("powershell.exe", "-NoProfile", "-Command", $"Add-LocalGroupMember -SID S-1-5-32-544 -Member {_account}");
    }

    /// <summary>A folder for the app's data that this account may write to. Its user may not see the one of the user who runs the tests.</summary>
    public static string NewDataFolder(string settingsJson)
    {
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "FsUiTests_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "settings.json"), settingsJson);
        Run("icacls.exe", folder, "/grant", "*S-1-5-32-545:(OI)(CI)M", "/T"); // whoever may use this computer
        return folder;
    }

    /// <summary>Starts the app with its window.</summary>
    /// <param name="folder">The app's data folder, from <see cref="NewDataFolder"/>.</param>
    /// <returns>The number of its process.</returns>
    public int StartApp(string exe, string dataFolderVariable, string folder)
    {
        RunScript(folder, $"set {dataFolderVariable}={folder}", $"start \"\" \"{exe}\"");
        int process = 0;
        bool started = Retry.WhileFalse(() =>
        {
            process = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)).FirstOrDefault()?.Id ?? 0;
            return process != 0;
        }, TimeSpan.FromSeconds(30), TimeSpan.FromMilliseconds(100)).Success;
        return started ? process : throw new InvalidOperationException("The app did not start within half a minute.");
    }

    /// <summary>Runs the app for one command and waits for its answer.</summary>
    public (int ExitCode, string Output) RunCommand(string exe, params string[] arguments)
    {
        string folder = NewDataFolder("{}");
        try
        {
            // A batch file waits for a windowed program. Its answer goes to a file, as a console of another user has nowhere to show it.
            string output = Path.Combine(folder, "output.txt");
            int exitCode = RunScript(folder, $"\"{exe}\" {string.Join(' ', arguments)} > \"{output}\"", "exit /b %ERRORLEVEL%");
            return (exitCode, File.ReadAllText(output));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    public void Dispose()
    {
        // The account's files are in use for a moment after its last program has ended.
        Run("powershell.exe", "-NoProfile", "-Command",
            $"$sid = (Get-LocalUser {_account}).SID.Value; Remove-LocalUser {_account}; " +
            "foreach ($try in 1..10) { try { Get-CimInstance Win32_UserProfile -Filter \"SID='$sid'\" | Remove-CimInstance -ErrorAction Stop; break } catch { Start-Sleep 1 } }");
    }

    /// <summary>Runs a batch file as the account, without administrator rights: Windows gives those only to a program that asks.</summary>
    private int RunScript(string folder, params string[] lines)
    {
        string script = Path.Combine(folder, "start.cmd");
        File.WriteAllLines(script, ["@echo off", .. lines]);
        using var process = Process.Start(new ProcessStartInfo("cmd.exe", ["/d", "/c", script])
        {
            UserName = _account,
            PasswordInClearText = _password,
            Domain = ".",
            LoadUserProfile = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = folder
        })!;
        if (process.WaitForExit(TimeSpan.FromMinutes(2))) return process.ExitCode;
        process.Kill(entireProcessTree: true);
        throw new InvalidOperationException($"'{string.Join("; ", lines)}' did not come to an end within two minutes.");
    }

    private static void Run(string program, params string[] arguments)
    {
        using var process = Process.Start(new ProcessStartInfo(program, arguments)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        })!;
        Task<string> error = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0) throw new InvalidOperationException($"{program} {arguments[0]} failed: {error.Result}{output}");
    }
}
