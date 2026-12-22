using System.Text.RegularExpressions;
using FluentServices.History;
using FluentServices.Services;
using FluentServices.Tests.Support;
using FluentServices.ViewModels;

namespace FluentServices.Tests.Localization;

/// <summary>
/// The four files of texts, checked for what the build on Windows or a user would otherwise be
/// the first to find.
/// </summary>
public partial class ResourceFilesTests
{
    private const string Reference = "en-US";

    public static TheoryData<string> Languages => RepoFiles.Languages;

    [Theory]
    [MemberData(nameof(Languages))]
    public void EveryLanguage_HasExactlyTheTextsEnglishHas(string language)
    {
        var english = RepoFiles.Texts(Reference).Keys.ToHashSet();
        var other = RepoFiles.Texts(language).Keys.ToHashSet();

        Assert.Empty(english.Except(other).Order());
        Assert.Empty(other.Except(english).Order());
    }

    /// <summary>
    /// The dots in a name are a path to the resource compiler, and a path cannot be a text and a
    /// folder of texts at once: with "A.B" there can be no "A.B.C". It compares without regard to
    /// case. A violation fails the build of the app, but only on Windows.
    /// </summary>
    [Fact]
    public void NoName_IsAlsoTheBeginningOfAnother()
    {
        string[] names = RepoFiles.Texts(Reference).Keys.Select(name => name.ToLowerInvariant()).ToArray();
        var all = names.ToHashSet();

        var both = names.Where(name => Parents(name).Any(all.Contains)).Order().ToArray();

        Assert.Empty(both);
        Assert.Equal(names.Length, all.Count);
    }

    private static IEnumerable<string> Parents(string name)
    {
        for (int dot = name.LastIndexOf('.'); dot > 0; dot = name.LastIndexOf('.', dot - 1)) yield return name[..dot];
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void ATranslation_HasThePlaceholdersOfTheEnglishText(string language)
    {
        var english = RepoFiles.Texts(Reference);
        var translated = RepoFiles.Texts(language);

        var different = english.Keys
            .Where(translated.ContainsKey)
            .Where(name => !Placeholders(english[name]).SetEquals(Placeholders(translated[name])))
            .Order().ToArray();

        Assert.Empty(different);
    }

    private static HashSet<string> Placeholders(string text) => Placeholder().Matches(text).Select(match => match.Value).ToHashSet();

    [GeneratedRegex(@"\{\d+\}")]
    private static partial Regex Placeholder();

    // Names that are put together at run time: the beginning is in the code, the rest is the name of an enum's member.
    private static readonly Dictionary<string, string[]> PutTogether = new()
    {
        ["State."] = Enum.GetNames<ServiceState>(),
        ["Startup."] = Enum.GetNames<StartupType>(),
        ["Event."] = Enum.GetNames<ServiceEventKind>(),
        ["Recovery.Action."] = Enum.GetNames<RecoveryAction>(),
        ["View."] = Enum.GetNames<ServiceView>(),
        ["Main.Sort."] = Enum.GetNames<ServiceSort>(),
        ["Dialog.Stop."] = ["Title", "OneFormat", "SeveralFormat", "Also", "Confirm"],
        ["Dialog.Restart."] = ["Title", "OneFormat", "SeveralFormat", "Also", "Confirm"]
    };

    /// <summary>A text that is missing shows as its name, and nobody notices before a user does.</summary>
    [Fact]
    public void EveryTextTheCodeAsksFor_IsThere()
    {
        var texts = RepoFiles.Texts(Reference).Keys.ToHashSet();
        IEnumerable<string> asked = RepoFiles.SourceFiles()
            .SelectMany(file => AskedFor().Matches(file.Content).Select(match => match.Groups[1].Value))
            .Where(name => !name.EndsWith('.') && name != "Some.Key")
            .Concat(PutTogether.SelectMany(group => group.Value.Select(rest => group.Key + rest)));

        Assert.Empty(asked.Except(texts).Order());
    }

    [Fact]
    public void EveryText_IsAskedForSomewhere()
    {
        string code = string.Concat(RepoFiles.SourceFiles().Select(file => file.Content));
        var composed = PutTogether.SelectMany(group => group.Value.Select(rest => group.Key + rest)).ToHashSet();

        IEnumerable<string> unused = RepoFiles.Texts(Reference).Keys
            .Where(name => !composed.Contains(name) && !code.Contains($"\"{name}\"") && !code.Contains($"'{name}'"));

        Assert.Empty(unused.Order());
    }

    /// <summary>The house rules for every text: no sharp s, which Swiss readers do without, and no em dash.</summary>
    [Theory]
    [MemberData(nameof(Languages))]
    public void NoText_HasACharacterTheProjectDoesWithout(string language) =>
        Assert.Empty(RepoFiles.Texts(language).Where(text => text.Value.Any(character => character is '\u00DF' or '\u2014')).Select(text => text.Key));

    [GeneratedRegex("""Loc\.(?:Get|Format)\(["']([A-Za-z0-9_.]+)["']""")]
    private static partial Regex AskedFor();
}
