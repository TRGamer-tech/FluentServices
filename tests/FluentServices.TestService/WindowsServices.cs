using System.Diagnostics;
using System.Text.RegularExpressions;

namespace FluentServices.TestService;

/// <summary>How a service that a test asks for is set up.</summary>
/// <param name="DisplayName">The name people read.</param>
public sealed record ServiceSetup(string DisplayName)
{
    /// <summary>The name that identifies the service. Without one it gets a name nobody else uses.</summary>
    public string? Name { get; init; }

    public string Description { get; init; } = "";

    /// <summary>When it starts, in the words of sc.exe: auto, delayed-auto, demand or disabled.</summary>
    public string Start { get; init; } = "demand";

    /// <summary>
    /// It has been started and stopped again. Of an automatic service that has not, on a machine that
    /// has only just started, the app takes it that Windows is yet to start it.
    /// </summary>
    public bool HasRun { get; init; }

    /// <summary>What it does beyond running, see <see cref="Does"/>.</summary>
    public string[] Told { get; init; } = [];

    /// <summary>The account it runs as; without one it is the system's, which can read the program wherever the tests were built.</summary>
    public string? Account { get; init; }

    /// <summary>The names of the services it depends on.</summary>
    public string[] DependsOn { get; init; } = [];

    /// <summary>The program it runs, if not the one next to the tests.</summary>
    public string Program { get; init; } = WindowsServices.ProgramFile;
}

/// <summary>
/// Services on this computer that a test made and that go again with it. They are made, looked at
/// and removed through sc.exe: the same door any other program uses, and independent of the code
/// under test. Making one needs administrator rights.
/// </summary>
public sealed partial class WindowsServices : IDisposable
{
    /// <summary>What the names begin with, for whoever finds a service that a test left behind.</summary>
    public const string Prefix = "FsTests_";

    private const int DoesNotExist = 1060, NotStarted = 1062, MarkedForDeletion = 1072, NameTaken = 1078;

    private readonly List<string> _made = [];

    /// <summary>The program of the service, which the build puts next to the tests.</summary>
    public static string ProgramFile => Path.Combine(AppContext.BaseDirectory, "FluentServices.TestService.exe");

    /// <returns>The name that identifies the service.</returns>
    public string Create(ServiceSetup setup)
    {
        string name = setup.Name ?? Prefix + Guid.NewGuid().ToString("N")[..8];
        List<string> arguments =
        [
            "create", name,
            "binPath=", $"\"{setup.Program}\" {string.Join(' ', setup.Told)}".TrimEnd(),
            "DisplayName=", setup.DisplayName,
            "start=", setup.Start
        ];
        if (setup.Account is not null) arguments.AddRange(["obj=", setup.Account]);
        if (setup.DependsOn.Length > 0) arguments.AddRange(["depend=", string.Join('/', setup.DependsOn)]);

        // One of an earlier test may still have the name for people: Windows keeps a removed
        // service until the last program that looks at it is done.
        var clock = Stopwatch.StartNew();
        (int exitCode, string output) = Run(arguments);
        while (exitCode is NameTaken or MarkedForDeletion && clock.Elapsed < TimeSpan.FromSeconds(15))
        {
            Thread.Sleep(500);
            (exitCode, output) = Run(arguments);
        }
        if (exitCode != 0) throw Failure(arguments, exitCode, output);

        _made.Add(name);
        if (setup.Description.Length > 0) Require(["description", name, setup.Description]);
        if (setup.HasRun)
        {
            Start(name);
            Stop(name);
        }
        return name;
    }

    public string Create(string displayName) => Create(new ServiceSetup(displayName));

    public static bool Exists(string name) => Run(["query", name]).ExitCode != DoesNotExist;

    /// <summary>What the service is doing, in the words of sc.exe, such as RUNNING or STOP_PENDING. Empty when there is no such service.</summary>
    public static string StateOf(string name) => State().Match(Run(["query", name]).Output).Groups[1].Value;

    /// <summary>Its settings as sc.exe prints them, e.g. with a line "START_TYPE : 2 AUTO_START (DELAYED)".</summary>
    public static string SettingsOf(string name) => Require(["qc", name]);

    /// <summary>What Windows does when it fails, as sc.exe prints that, e.g. "RESTART -- Delay = 60000 milliseconds."</summary>
    public static string RecoveryOf(string name) => Require(["qfailure", name]) + Require(["qfailureflag", name]);

    /// <summary>
    /// Sets what Windows does when the service fails: restart it after the first failure and the
    /// second, run a program after every later one, and count anew after a day.
    /// </summary>
    public static void SetRecovery(string name)
    {
        // The program is one that ends at once: a service that a test lets crash three times runs it for real.
        Require(["failure", name, "reset=", "86400", "actions=", "restart/60000/restart/60000/run/0", "command=", @"C:\Windows\System32\cmd.exe /c exit 0"]);
        Require(["failureflag", name, "1"]);
    }

    /// <summary>Starts the service from outside the code under test, and waits until it runs.</summary>
    /// <param name="told">What it is to do this one time, see <see cref="Does"/>.</param>
    public static void Start(string name, params string[] told)
    {
        Require(["start", name, .. told]);
        WaitFor(name, "RUNNING");
    }

    /// <summary>Stops the service from outside the code under test, and waits until it has ended.</summary>
    public static void Stop(string name)
    {
        (int exitCode, string output) = Run(["stop", name]);
        if (exitCode is NotStarted or DoesNotExist) return;
        if (exitCode != 0) throw new InvalidOperationException($"sc stop {name} failed: {output}");
        WaitFor(name, "STOPPED");
    }

    /// <summary>Pauses the service from outside the code under test.</summary>
    public static void Pause(string name)
    {
        Require(["pause", name]);
        WaitFor(name, "PAUSED");
    }

    /// <summary>Waits until the service is in the given state, in the words of sc.exe.</summary>
    public static void WaitFor(string name, string state)
    {
        var clock = Stopwatch.StartNew();
        while (StateOf(name) != state)
        {
            if (clock.Elapsed > TimeSpan.FromSeconds(60)) throw new InvalidOperationException($"The service {name} is {StateOf(name)} instead of {state} after a minute.");
            Thread.Sleep(100);
        }
    }

    /// <summary>Removes one of the services before the test ends.</summary>
    public void Delete(string name)
    {
        Stop(name);
        (int exitCode, string output) = Run(["delete", name]);
        // Windows removes it as soon as the last program that looks at it is done.
        if (exitCode is not (0 or DoesNotExist or MarkedForDeletion)) throw new InvalidOperationException($"sc delete {name} failed: {output}");
        _made.Remove(name);
    }

    public void Dispose()
    {
        // The last one first: it may depend on one made before it.
        foreach (string name in _made.AsEnumerable().Reverse().ToList())
        {
            try
            {
                Delete(name);
            }
            catch (InvalidOperationException ex)
            {
                Console.WriteLine(ex.Message);
            }
        }
    }

    private static string Require(IReadOnlyList<string> arguments)
    {
        (int exitCode, string output) = Run(arguments);
        return exitCode == 0 ? output : throw Failure(arguments, exitCode, output);
    }

    private static InvalidOperationException Failure(IReadOnlyList<string> arguments, int exitCode, string output) =>
        new($"sc {string.Join(' ', arguments)} failed with exit code {exitCode}: {output}");

    private static (int ExitCode, string Output) Run(IReadOnlyList<string> arguments)
    {
        using var process = Process.Start(new ProcessStartInfo("sc.exe", arguments)
        {
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true
        })!;
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output);
    }

    [GeneratedRegex(@"STATE\s*:\s*\d+\s+(\w+)")]
    private static partial Regex State();
}
