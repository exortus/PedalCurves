using System.Globalization;
using System.Resources;
using System.Text.RegularExpressions;
using PedalCurves.App.Localization;

namespace PedalCurves.App.Tests;

public sealed partial class LocalizationTests
{
    private static readonly ResourceManager Resources =
        new("PedalCurves.App.Localization.Strings", typeof(LocalizationService).Assembly);

    [GeneratedRegex(@"\{\d+\}")]
    private static partial Regex Placeholder();

    private static Dictionary<string, string> Load(string tag)
    {
        var set = Resources.GetResourceSet(CultureInfo.GetCultureInfo(tag), createIfNotExists: true, tryParents: false)!;
        var map = new Dictionary<string, string>();
        foreach (System.Collections.DictionaryEntry e in set) map[(string)e.Key] = (string)e.Value!;
        return map;
    }

    [Theory]
    [InlineData("pt-BR")]
    [InlineData("ru")]
    public void Translation_HasSameKeysAndPlaceholdersAsEnglish(string tag)
    {
        var en = Load("en");
        var other = Load(tag);

        Assert.Equal(en.Keys.Order(StringComparer.Ordinal), other.Keys.Order(StringComparer.Ordinal));
        foreach ((string key, string text) in en)
        {
            Assert.False(string.IsNullOrWhiteSpace(other[key]), key);
            Assert.Equal(
                Placeholder().Matches(text).Select(m => m.Value).Order(),
                Placeholder().Matches(other[key]).Select(m => m.Value).Order());
        }
    }

    [Theory]
    [InlineData("pt", "pt-BR")]
    [InlineData("pt-PT", "pt-BR")]
    [InlineData("ru-RU", "ru")]
    [InlineData("de-DE", "en")]
    [InlineData("", "en")]
    [InlineData(null, "en")]
    public void Normalize_MapsToSupportedLanguage(string? input, string expected)
        => Assert.Equal(expected, LocalizationService.Normalize(input).Name);

    [Fact]
    public void SetLanguage_ChangesTextAndRaisesPropertyChanged()
    {
        var loc = new LocalizationService("en");
        int raised = 0;
        loc.PropertyChanged += (_, _) => raised++;

        Assert.Equal("BRAKE", loc["AxisCurves_Brake"]);
        loc.SetLanguage("pt-BR");

        Assert.Equal("FREIO", loc["AxisCurves_Brake"]);
        Assert.Equal(1, raised);
        loc.SetLanguage("pt-BR");
        Assert.Equal(1, raised);
    }

    [Fact]
    public void UnknownKey_ReturnsTheKey() => Assert.Equal("Nope", new LocalizationService("en")["Nope"]);
}
