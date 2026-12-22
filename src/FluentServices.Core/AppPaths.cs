namespace FluentServices;

/// <summary>
/// Where the app keeps its own files: settings and logs. Everything derives from one folder, so a
/// test (or a portable copy) can point the whole app somewhere else.
/// </summary>
public sealed class AppPaths
{
    /// <summary>Environment variable that overrides the data folder.</summary>
    public const string DataFolderVariable = "FLUENTSERVICES_DATA";

    /// <summary>The paths of the Windows account the app runs as, unless the environment variable names a data folder.</summary>
    public AppPaths()
        : this(Environment.GetEnvironmentVariable(DataFolderVariable), Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData))
    {
    }

    /// <param name="overridden">What the environment variable says; null or empty when it is not set.</param>
    /// <param name="localAppData">Where Windows has the account keep what its programs store on this computer.</param>
    internal AppPaths(string? overridden, string localAppData)
    {
        if (overridden is { Length: > 0 })
        {
            DataFolder = overridden;
            return;
        }

        // Publisher, then product, as Windows programs do. It stays with the computer rather than
        // roaming with the account: the pinned services are those of this computer. And it is not the
        // folder %LOCALAPPDATA%\FluentServices, which the installer puts the app into and deletes
        // with everything in it.
        PublisherFolder = Path.Combine(localAppData, "TRGamer-tech");
        DataFolder = Path.Combine(PublisherFolder, "FluentServices");
    }

    public AppPaths(string dataFolder) => DataFolder = dataFolder;

    public string DataFolder { get; }
    public string SettingsFile => Path.Combine(DataFolder, "settings.json");

    /// <summary>A file directly in the data folder.</summary>
    public string File(string name) => Path.Combine(DataFolder, name);

    /// <summary>
    /// The folder above the data folder, which holds nothing but the files of the publisher's apps;
    /// null for a data folder that somebody chose.
    /// </summary>
    internal string? PublisherFolder { get; }
}
