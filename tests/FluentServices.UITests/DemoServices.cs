namespace FluentServices.UITests;

/// <summary>
/// Services that could be somebody's own, for the pictures of the README: a computer at home that
/// looks after a NAS, photos and a few other things. All of them are the service of the tests, in
/// folders and under names a user might have given them. Every other service the tests make has a
/// name that begins with FsTests_. So these are only made where the machine has none of the names,
/// and they are removed again when the tests that share them are done.
/// </summary>
public sealed class DemoServices : IDisposable
{
    /// <summary>The one that others need: stopping it is a question worth a picture.</summary>
    public const string Connection = "NAS Connection";

    /// <summary>The one with something to tell: it has crashed once and ended with an error after that.</summary>
    public const string PhotoSync = "Photo Sync";

    /// <summary>The error of Windows that Photo Sync ended with: "The network path was not found."</summary>
    private const int NetworkPathNotFound = 53;

    private const string LocalService = @"NT AUTHORITY\LocalService", NetworkService = @"NT AUTHORITY\NetworkService";

    /// <param name="Name">The name that identifies the service; also what its program is called.</param>
    /// <param name="Setup">Everything else about it. The names in DependsOn are the short ones.</param>
    private sealed record DemoService(string Name, ServiceSetup Setup, bool Runs = true);

    private static readonly DemoService[] All =
    [
        new("NasConnection", new ServiceSetup(Connection) { Description = "Keeps the shares of the NAS in the cellar connected.", Start = "auto" }),
        new("BackupAgent", new ServiceSetup("Backup Agent") { Description = "Copies changed documents to the NAS every hour.", Start = "delayed-auto", DependsOn = ["NasConnection"] }),
        new("PhotoSync", new ServiceSetup(PhotoSync) { Description = "Mirrors the Pictures folder to the photo share of the NAS.", Start = "auto", DependsOn = ["NasConnection"] }, Runs: false),
        new("MediaIndexer", new ServiceSetup("Media Indexer") { Description = "Keeps the catalogue of films and music up to date.", Start = "auto", Account = LocalService, DependsOn = ["NasConnection"] }),
        new("HomeDashboard", new ServiceSetup("Home Dashboard") { Description = "Serves the dashboard for the tablet in the hallway.", Start = "delayed-auto", Account = NetworkService }),
        new("UpsMonitor", new ServiceSetup("UPS Monitor") { Description = "Shuts the computer down before the battery of the UPS is empty.", Start = "auto", Account = LocalService }),
        new("WeatherStation", new ServiceSetup("Weather Station") { Description = "Collects the readings of the station on the roof.", Told = [Does.Pause], Account = LocalService }),
        new("GameServer", new ServiceSetup("Game Server") { Description = "Hosts the Friday round with friends." }, Runs: false)
    ];

    private readonly Lazy<WindowsServices> _made;
    private readonly List<string> _folders = [];
    private WindowsServices? _windows;

    public DemoServices() => _made = new Lazy<WindowsServices>(Make);

    /// <summary>The names that identify the services, in the order the list shows them.</summary>
    public static IReadOnlyList<string> Names { get; } = [.. All.OrderBy(service => service.Setup.DisplayName, StringComparer.Ordinal).Select(service => service.Name)];

    /// <summary>The names people read.</summary>
    public static IReadOnlyList<string> DisplayNames { get; } = [.. All.Select(service => service.Setup.DisplayName)];

    /// <summary>
    /// Makes the services and their history, the first time it is called: a test that is skipped
    /// never calls it, so nothing is made for tests that do not run. Where the machine already has
    /// one of them, the calling test is skipped. What went wrong the first time is what every later
    /// call reports, too.
    /// </summary>
    public void Prepare() => _ = _made.Value;

    public void Dispose()
    {
        _windows?.Dispose();
        foreach (string folder in _folders)
        {
            // The program of a service that has just ended is in use for a moment longer.
            AppSession.Eventually(() =>
            {
                Directory.Delete(folder, recursive: true);
                return true;
            }, seconds: 10);
        }
    }

    private WindowsServices Make()
    {
        string[] taken = [.. All.Where(service => WindowsServices.Exists(service.Name) || Directory.Exists(FolderOf(service))).Select(service => service.Name)];
        Skip.If(taken.Length > 0,
            $"This machine already has {string.Join(", ", taken)}, which these tests would remove. If an earlier run of them left it behind, remove it with \"sc delete\" and delete its folder in {ProgramFiles}.");

        _windows = new WindowsServices();
        foreach (DemoService service in All) _windows.Create(service.Setup with { Name = service.Name, Program = InstallProgram(service) });

        // What Photo Sync has been through. Windows starts the connection it needs along with it.
        WindowsServices.Start("PhotoSync");
        WindowsServices.Stop("PhotoSync");
        WindowsServices.Start("PhotoSync", Does.Crash);
        WindowsServices.WaitFor("PhotoSync", "STOPPED");
        WindowsServices.Start("PhotoSync", Does.EndWithError(NetworkPathNotFound));
        WindowsServices.WaitFor("PhotoSync", "STOPPED");

        foreach (DemoService service in All)
        {
            if (service.Runs && WindowsServices.StateOf(service.Name) != "RUNNING") WindowsServices.Start(service.Name);
        }
        WindowsServices.Pause("WeatherStation");
        return _windows;
    }

    private static string ProgramFiles => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);

    private static string FolderOf(DemoService service) => Path.Combine(ProgramFiles, service.Setup.DisplayName);

    /// <summary>Copies the program of the tests' service to where a program of that name would be.</summary>
    private string InstallProgram(DemoService service)
    {
        string folder = FolderOf(service), source = Path.GetDirectoryName(WindowsServices.ProgramFile)!;
        _folders.Add(folder);
        string program = Path.Combine(folder, service.Name + ".exe");
        Directory.CreateDirectory(folder);
        File.Copy(WindowsServices.ProgramFile, program);

        // The program looks for the rest under the names the build gave it.
        IEnumerable<string> rest = new[] { "FluentServices.TestService.*", "System.ServiceProcess.ServiceController.dll" }
            .SelectMany(pattern => Directory.EnumerateFiles(source, pattern, SearchOption.AllDirectories))
            .Where(file => file != WindowsServices.ProgramFile);
        foreach (string file in rest)
        {
            string copy = Path.Combine(folder, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy);
        }
        return program;
    }
}
