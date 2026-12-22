using FluentServices.Tests.Support;

namespace FluentServices.Tests;

public sealed class DataFolderDeletionTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    // Laid out as under %LOCALAPPDATA%: the paths of an account, as the app has them without an environment variable.
    private AppPaths Paths => new(null, _temp.Path);
    private string InstallFolder => _temp.File("FluentServices");
    private string PublisherFolder => _temp.File("TRGamer-tech");

    private static readonly string[] AppFilesOfEveryKind =
    [
        "App_Log.txt", "App_Log_001.txt", "Crash_Log.txt", "Error_Log.txt",
        "settings.json", "settings.json.tmp", "settings.unreadable.json", "start-with-windows"
    ];

    /// <summary>What Velopack keeps in the folder it installs the app into for one user, and a file of the user's own.</summary>
    private static readonly string[] FilesOfOthers = ["Update.exe", "current/FluentServices.exe", "notes.txt"];

    private static void Write(string folder, IEnumerable<string> names)
    {
        foreach (string name in names)
        {
            string file = Path.Combine(folder, name.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, "content");
        }
    }

    private static string[] FilesIn(string folder) =>
        Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(folder, file).Replace(Path.DirectorySeparatorChar, '/'))
            .Order(StringComparer.Ordinal)
            .ToArray();

    [Fact]
    public void TheAppsFiles_Go_AndSoDoTheFoldersThatWereThereForThemAlone()
    {
        Write(Paths.DataFolder, AppFilesOfEveryKind);

        DataFolderDeletion.Run(Paths);

        Assert.False(Directory.Exists(Paths.DataFolder));
        Assert.False(Directory.Exists(PublisherFolder));
        Assert.True(Directory.Exists(_temp.Path));
    }

    [Fact]
    public void WhatIsNotTheApps_Stays_AndTheFolderWithIt()
    {
        Write(Paths.DataFolder, AppFilesOfEveryKind);
        Write(Paths.DataFolder, ["notes.txt", "Backup/settings.json"]);

        DataFolderDeletion.Run(Paths);

        Assert.Equal(["Backup/settings.json", "notes.txt"], FilesIn(Paths.DataFolder));
    }

    [Fact]
    public void TheFoldersOfThePublishersOtherApps_AndTheInstalledApp_AreNotTouched()
    {
        Write(Paths.DataFolder, AppFilesOfEveryKind);
        Write(PublisherFolder, ["FluentTaskScheduler/settings.json", "KeptBySetup/settings.json"]);
        Write(InstallFolder, FilesOfOthers);

        DataFolderDeletion.Run(Paths);

        Assert.Equal(["FluentTaskScheduler/settings.json", "KeptBySetup/settings.json"], FilesIn(PublisherFolder));
        Assert.Equal(FilesOfOthers.Order(StringComparer.Ordinal), FilesIn(InstallFolder));
    }

    [Fact]
    public void ADataFolderThatSomebodyChose_LosesTheAppsFilesOnly_AndNothingAroundItIsTouched()
    {
        string chosen = _temp.File("Chosen");
        Write(chosen, AppFilesOfEveryKind);
        Write(chosen, ["notes.txt"]);
        Write(_temp.Path, ["beside.txt"]);

        DataFolderDeletion.Run(new AppPaths(chosen, _temp.Path));

        Assert.Equal(["notes.txt"], FilesIn(chosen));
        Assert.True(File.Exists(_temp.File("beside.txt")));
    }

    [Fact]
    public void WithNothingThere_NothingHappens()
    {
        DataFolderDeletion.Run(Paths);

        Assert.Empty(Directory.GetFileSystemEntries(_temp.Path));
    }

    [Fact]
    public void AReadOnlyFile_GoesAsWell()
    {
        Write(Paths.DataFolder, ["settings.json"]);
        File.SetAttributes(Path.Combine(Paths.DataFolder, "settings.json"), FileAttributes.ReadOnly);

        DataFolderDeletion.Run(Paths);

        Assert.False(Directory.Exists(Paths.DataFolder));
    }

    [SkippableFact]
    public void AFileThatIsInUse_Stays_AndTheRestGoes()
    {
        Skip.IfNot(OperatingSystem.IsWindows(), "Only Windows refuses to delete a file that is open.");
        Write(Paths.DataFolder, ["App_Log.txt", "settings.json"]);

        using (File.Open(Path.Combine(Paths.DataFolder, "App_Log.txt"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            DataFolderDeletion.Run(Paths);
        }

        Assert.Equal(["App_Log.txt"], FilesIn(Paths.DataFolder));
    }
}
