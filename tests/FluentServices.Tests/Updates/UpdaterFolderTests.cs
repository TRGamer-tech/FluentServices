using FluentServices.Tests.Support;
using FluentServices.Updates;

namespace FluentServices.Tests.Updates;

public sealed class UpdaterFolderTests : IDisposable
{
    // What the updater makes when it may not write to the folder the app is installed in.
    private static readonly string[] OfTheUpdater =
        ["Update.exe", "packages/FluentServices-2.0.1-win-x64-full.nupkg", "packages/VelopackTemp/tmp_1/FluentServices.exe"];

    private readonly TempFolder _localAppData = new();
    private readonly List<string> _failures = [];

    public void Dispose() => _localAppData.Dispose();

    private string Folder => _localAppData.File("FluentServices");

    private void Write(params string[] names)
    {
        foreach (string name in names)
        {
            string file = Path.Combine(Folder, name);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, name);
        }
    }

    private string[] Files() =>
        [.. Directory.EnumerateFiles(Folder, "*", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(Folder, file).Replace(Path.DirectorySeparatorChar, '/'))
            .Order(StringComparer.Ordinal)];

    private void Delete() => UpdaterFolder.Delete(_localAppData.Path, (exception, message) => _failures.Add($"{message} {exception.Message}"));

    [Fact]
    public void WhatTheUpdaterKeptInTheProfile_GoesWithTheApp()
    {
        Write(OfTheUpdater);

        Delete();

        Assert.False(Directory.Exists(Folder));
        Assert.Empty(_failures);
    }

    [Fact]
    public void WhatIsNotTheUpdaters_Stays()
    {
        Write([.. OfTheUpdater, "notes.txt"]); // somebody made a file here

        Delete();

        Assert.Equal(["notes.txt"], Files());
        Assert.False(Directory.Exists(Path.Combine(Folder, "packages")));
        Assert.Empty(_failures);
    }

    /// <summary>Somebody can have the app twice: for all users, and in this very folder for this user alone.</summary>
    [Fact]
    public void AnInstallationInTheProfile_StaysAsItIs()
    {
        string[] installation = ["Update.exe", "current/FluentServices.exe", "packages/FluentServices-2.0.1-win-x64-full.nupkg"];
        Write(installation);

        Delete();

        Assert.Equal(installation, Files());
    }

    [Fact]
    public void WithoutSuchAFolder_ThereIsNothingToDo()
    {
        Delete();

        Assert.Empty(Directory.EnumerateFileSystemEntries(_localAppData.Path));
        Assert.Empty(_failures);
    }

    [SkippableFact]
    public void AFileInUse_IsLeft_AndTheUninstallGoesOn()
    {
        Skip.IfNot(OperatingSystem.IsWindows(), "only Windows keeps a file that is open elsewhere from being deleted");
        Write(OfTheUpdater);

        using (new FileStream(Path.Combine(Folder, "Update.exe"), FileMode.Open, FileAccess.Read, FileShare.Read)) Delete();

        Assert.Equal(["Update.exe"], Files());
        Assert.Contains(Folder, Assert.Single(_failures));
    }

    [Fact]
    public void AnInstalledPackage_IsDeleted_AndOneThatIsStillToBeInstalled_Stays()
    {
        Write("packages/FluentServices-2.0.0-win-x64-full.nupkg", "packages/FluentServices-2.0.1-win-x64-full.nupkg", "packages/FluentServices-2.0.2-win-x64-full.nupkg",
            "packages/FluentServices-latest-win-x64-full.nupkg", "packages/Other-1.0.0-win-x64-full.nupkg", "packages/.betaId", "Update.exe");

        DeleteInstalled(2, 0, 1);

        Assert.Equal(["Update.exe", "packages/.betaId", "packages/FluentServices-2.0.2-win-x64-full.nupkg", "packages/FluentServices-latest-win-x64-full.nupkg", "packages/Other-1.0.0-win-x64-full.nupkg"], Files());
        Assert.Empty(_failures);
    }

    [Fact]
    public void WithoutPackages_ThereIsNothingToClearAway()
    {
        DeleteInstalled(2, 0, 1);

        Assert.Empty(Directory.EnumerateFileSystemEntries(_localAppData.Path));
        Assert.Empty(_failures);
    }

    // The version of an assembly has four parts.
    private void DeleteInstalled(int major, int minor, int build) =>
        UpdaterFolder.DeleteInstalled(Path.Combine(Folder, "packages"), new AppInfo(new Version(major, minor, build, 0)), (exception, message) => _failures.Add($"{message} {exception.Message}"));
}
