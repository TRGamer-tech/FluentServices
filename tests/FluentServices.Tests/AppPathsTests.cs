namespace FluentServices.Tests;

public class AppPathsTests
{
    // What Windows answers for %LOCALAPPDATA%, and what stands in for it here.
    private static readonly string LocalAppData = Path.Combine(Path.GetTempPath(), "Local");

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void TheDataFolder_IsThePublishersFolderForTheApp_InWhatTheAccountKeepsOnThisComputer(string? variable)
    {
        var paths = new AppPaths(variable, LocalAppData);

        Assert.Equal(Path.Combine(LocalAppData, "TRGamer-tech", "FluentServices"), paths.DataFolder);
    }

    [Fact]
    public void TheInstallersFolder_IsNotTheDataFolder()
    {
        // Uninstalling deletes %LOCALAPPDATA%\FluentServices with everything in it.
        var paths = new AppPaths(null, LocalAppData);

        Assert.DoesNotContain(Path.Combine(LocalAppData, "FluentServices"), paths.DataFolder);
        Assert.Equal(Path.Combine(LocalAppData, "TRGamer-tech"), paths.PublisherFolder);
    }

    [Fact]
    public void AFolderNamedByTheEnvironmentVariable_IsTheDataFolder_AndWhatIsAroundItIsNotTheApps()
    {
        string chosen = Path.Combine(Path.GetTempPath(), "Chosen");

        var paths = new AppPaths(chosen, LocalAppData);

        Assert.Equal(chosen, paths.DataFolder);
        Assert.Null(paths.PublisherFolder);
    }

    [Fact]
    public void AFolderGivenInCode_IsTheDataFolder_AndWhatIsAroundItIsNotTheApps()
    {
        var paths = new AppPaths(LocalAppData);

        Assert.Equal(LocalAppData, paths.DataFolder);
        Assert.Null(paths.PublisherFolder);
    }

    [Fact]
    public void EverythingTheAppKeeps_LiesInTheDataFolder()
    {
        var paths = new AppPaths(LocalAppData);

        Assert.Equal(Path.Combine(LocalAppData, "settings.json"), paths.SettingsFile);
        Assert.Equal(Path.Combine(LocalAppData, "App_Log.txt"), paths.File("App_Log.txt"));
    }

    [Fact]
    public void TheApp_AsksWindowsForTheFolderOfTheAccount_AndTheEnvironmentForTheVariable()
    {
        string? before = Environment.GetEnvironmentVariable(AppPaths.DataFolderVariable);
        string chosen = Path.Combine(Path.GetTempPath(), "Chosen");
        try
        {
            Environment.SetEnvironmentVariable(AppPaths.DataFolderVariable, null);
            string ofTheAccount = new AppPaths().DataFolder;
            Environment.SetEnvironmentVariable(AppPaths.DataFolderVariable, chosen);
            string named = new AppPaths().DataFolder;

            Assert.Equal(
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TRGamer-tech", "FluentServices"),
                ofTheAccount);
            Assert.Equal(chosen, named);
        }
        finally
        {
            Environment.SetEnvironmentVariable(AppPaths.DataFolderVariable, before);
        }
    }
}
