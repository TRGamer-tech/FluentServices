using FluentServices.Localization;

namespace FluentServices.Tests.Support;

/// <summary>
/// The texts the app shows are looked up through one static function, <see cref="Loc.Use"/>. Tests
/// that need the real ones, and with them the tests that rely on there being none, take turns.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class LocalizedTextCollection
{
    public const string Name = "Localized text";
}

/// <summary>The app's texts in one language, for as long as this exists.</summary>
public sealed class LocalizedText : IDisposable
{
    public LocalizedText(string language = "en-US")
    {
        IReadOnlyDictionary<string, string> texts = RepoFiles.Texts(language);
        Loc.Use(key => texts.GetValueOrDefault(key));
    }

    public void Dispose() => Loc.Use(static _ => null);
}
