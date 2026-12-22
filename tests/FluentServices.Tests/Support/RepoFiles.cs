using System.Xml.Linq;
using FluentServices.Localization;

namespace FluentServices.Tests.Support;

/// <summary>
/// Files of the app project that the library depends on. The tests read them from
/// the source tree, so what is checked is what ships.
/// </summary>
internal static class RepoFiles
{
    private static readonly string Sources = Path.Combine(FindRoot(), "src");
    private static readonly string AppProject = Path.Combine(Sources, "FluentServices");

    /// <summary>The app's icon, which the notification area icon is drawn from.</summary>
    public static string AppIcon => Path.Combine(AppProject, "Assets", "AppIcon.ico");

    public static TheoryData<string> Languages => new(AppLanguages.Supported);

    /// <summary>The texts of one language, by resource name.</summary>
    public static IReadOnlyDictionary<string, string> Texts(string language) =>
        XDocument.Load(Path.Combine(AppProject, "Strings", language, "Resources.resw"))
            .Root!.Elements("data")
            .ToDictionary(data => (string)data.Attribute("name")!, data => (string?)data.Element("value") ?? "");

    /// <summary>The C# and XAML files of the app and its library, by name and with their content.</summary>
    public static IEnumerable<(string Name, string Content)> SourceFiles() =>
        Directory.EnumerateFiles(Sources, "*", SearchOption.AllDirectories)
            .Where(file => Path.GetExtension(file) is ".cs" or ".xaml")
            .Where(file => !Path.GetRelativePath(Sources, file).Split(Path.DirectorySeparatorChar).Any(folder => folder is "obj" or "bin"))
            .Select(file => (Path.GetFileName(file), File.ReadAllText(file)));

    private static string FindRoot()
    {
        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "FluentServices.sln"))) return folder.FullName;
        }
        throw new InvalidOperationException($"No FluentServices.sln above {AppContext.BaseDirectory}: these tests have to run from within the repository.");
    }
}
