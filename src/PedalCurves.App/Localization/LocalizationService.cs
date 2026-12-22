using System.ComponentModel;
using System.Globalization;
using System.Resources;

namespace PedalCurves.App.Localization;

/// <summary>
/// Runtime localization (English, Brazilian Portuguese, Russian) without restarting the app.
/// Indexer bindings ({Binding Loc[Key]}) refresh when <see cref="SetLanguage"/> raises PropertyChanged.
/// </summary>
public sealed class LocalizationService : INotifyPropertyChanged
{
    /// <summary>Language tags in the order they are offered in the language box.</summary>
    public static IReadOnlyList<string> SupportedTags { get; } = ["en", "pt-BR", "ru"];

    private readonly ResourceManager _resources =
        new("PedalCurves.App.Localization.Strings", typeof(LocalizationService).Assembly);

    private CultureInfo _culture;

    public LocalizationService(string languageTag)
    {
        _culture = Normalize(languageTag);
        ApplyThreadCulture();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string LanguageTag => _culture.Name;

    public string this[string key] => _resources.GetString(key, _culture) ?? key;

    public void SetLanguage(string languageTag)
    {
        CultureInfo next = Normalize(languageTag);
        if (next.Equals(_culture))
        {
            return;
        }

        _culture = next;
        ApplyThreadCulture();
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
    }

    /// <summary>Maps any tag to one of <see cref="SupportedTags"/>; unknown or empty tags become English.</summary>
    public static CultureInfo Normalize(string? languageTag)
    {
        if (!string.IsNullOrWhiteSpace(languageTag))
        {
            if (languageTag.StartsWith("pt", StringComparison.OrdinalIgnoreCase))
            {
                return CultureInfo.GetCultureInfo("pt-BR");
            }

            if (languageTag.StartsWith("ru", StringComparison.OrdinalIgnoreCase))
            {
                return CultureInfo.GetCultureInfo("ru");
            }
        }

        return CultureInfo.GetCultureInfo("en");
    }

    /// <summary>The language to use on first run: the Windows display language when supported, otherwise English.</summary>
    public static string DetectSystemLanguage() => Normalize(CultureInfo.CurrentUICulture.Name).Name;

    private void ApplyThreadCulture()
    {
        Thread.CurrentThread.CurrentCulture = _culture;
        Thread.CurrentThread.CurrentUICulture = _culture;
        CultureInfo.DefaultThreadCurrentCulture = _culture;
        CultureInfo.DefaultThreadCurrentUICulture = _culture;
    }
}
