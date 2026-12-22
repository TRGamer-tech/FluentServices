using FluentServices.Services;

namespace FluentServices.Tests.Services;

public class ProgramPathTests
{
    private static string Of(string commandLine, params string[] files) =>
        ProgramPath.Of(commandLine, path => files.Contains(path, StringComparer.OrdinalIgnoreCase));

    [Theory]
    [InlineData(@"C:\Windows\system32\svchost.exe -k netsvcs -p", @"C:\Windows\system32\svchost.exe")]
    [InlineData(@"C:\Windows\System32\spoolsv.exe", @"C:\Windows\System32\spoolsv.exe")]
    public void WithoutSpacesInThePath_TheProgramIsTheFirstWord(string commandLine, string expected)
    {
        Assert.Equal(expected, Of(commandLine, expected));
        Assert.Equal(expected, Of(commandLine));
    }

    [Theory]
    [InlineData("\"C:\\Program Files\\App\\app.exe\" --service", @"C:\Program Files\App\app.exe")]
    [InlineData("  \"C:\\Program Files\\App\\app.exe\"", @"C:\Program Files\App\app.exe")]
    [InlineData("\"C:\\Program Files\\App\\app.exe", @"C:\Program Files\App\app.exe")]
    public void QuotationMarks_SayWhereTheProgramEnds(string commandLine, string expected)
    {
        Assert.Equal(expected, Of(commandLine));
    }

    [Fact]
    public void WithoutThem_ItIsTheShortestPathThatExists_AsForWindows()
    {
        const string commandLine = @"C:\Program Files\My App\app.exe -config C:\My Data\app.ini";

        Assert.Equal(@"C:\Program Files\My App\app.exe", Of(commandLine, @"C:\Program Files\My App\app.exe"));
        // The well-known trap: somebody put a program where the first space cuts the path off.
        Assert.Equal(@"C:\Program.exe", Of(commandLine, @"C:\Program Files\My App\app.exe", @"C:\Program.exe"));
    }

    [Fact]
    public void WhenThereIsNoSuchFile_ItIsWhatLooksLikeAProgram()
    {
        Assert.Equal(@"C:\Program Files\Gone\gone.exe", Of(@"C:\Program Files\Gone\gone.exe -k"));
        Assert.Equal(@"C:\Tools\service", Of(@"C:\Tools\service -k"));
    }

    [Fact]
    public void AMissingExtension_IsMadeUp()
    {
        Assert.Equal(@"C:\Tools\agent.exe", Of(@"C:\Tools\agent -k", @"C:\Tools\agent.exe"));
    }

    [Theory]
    [InlineData(@"\SystemRoot\System32\service.exe")]
    [InlineData(@"system32\service.exe -k")]
    [InlineData(@"\??\C:\Windows\System32\service.exe")]
    public void PathsTheKernelUnderstands_AreMadeWhole(string commandLine)
    {
        string program = Of(commandLine);

        Assert.EndsWith(@"\System32\service.exe", program, StringComparison.OrdinalIgnoreCase);
        Assert.Matches(@"^[A-Za-z]:\\", program);
    }

    [Fact]
    public void NothingComesOfNothing() => Assert.Equal("", Of("  "));

    [Theory]
    [InlineData(@"C:\Windows\System32\svchost.exe -k netsvcs -p", "svchost.exe")]
    [InlineData("\"C:\\Program Files\\App\\app.exe\" --config \"D:\\Data\\app.json\"", "app.exe")]
    [InlineData(@"C:\Windows\System32\lsass", "lsass")]
    [InlineData(@"C:\Windows\System32\lsass -x", "lsass")]
    [InlineData("service.exe", "service.exe")]
    [InlineData("", "")]
    public void TheNameOfTheProgram_HasNeitherFolderNorArguments(string commandLine, string expected) =>
        Assert.Equal(expected, ProgramPath.NameIn(commandLine));
}
