using CommunityToolkit.Mvvm.ComponentModel;
using PedalCurves.App.Localization;

namespace PedalCurves.App.ViewModels;

/// <summary>Window-level state: the pedal curves page and the interface language.</summary>
public sealed class ShellViewModel : ObservableObject
{
    private readonly Action<string>? _saveLanguage;
    private int _selectedLanguageIndex;

    public ShellViewModel(LocalizationService localization, AxisCurvesViewModel curves, Action<string>? saveLanguage = null)
    {
        Loc = localization;
        Curves = curves;
        _saveLanguage = saveLanguage;
        _selectedLanguageIndex = Math.Max(0, IndexOfTag(localization.LanguageTag));
    }

    public LocalizationService Loc { get; }

    public AxisCurvesViewModel Curves { get; }

    /// <summary>Names are shown in their own language so they stay readable whatever the current one is.</summary>
    public IReadOnlyList<string> LanguageNames { get; } = ["English", "Português (Brasil)", "Русский"];

    public string Version => AppInfo.Version;

    public int SelectedLanguageIndex
    {
        get => _selectedLanguageIndex;
        set
        {
            if (value < 0 || value >= LocalizationService.SupportedTags.Count) return;
            if (!SetProperty(ref _selectedLanguageIndex, value)) return;
            string tag = LocalizationService.SupportedTags[value];
            Loc.SetLanguage(tag);
            _saveLanguage?.Invoke(tag);
        }
    }

    private static int IndexOfTag(string tag)
    {
        for (int i = 0; i < LocalizationService.SupportedTags.Count; i++)
        {
            if (string.Equals(LocalizationService.SupportedTags[i], tag, StringComparison.OrdinalIgnoreCase)) return i;
        }

        return -1;
    }
}
