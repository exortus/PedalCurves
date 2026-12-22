using System.IO;
using PedalCurves.App.Localization;
using PedalCurves.App.ViewModels;

namespace PedalCurves.App.Tests;

public sealed class ShellViewModelTests
{
    private static string TempProfile() =>
        Path.Combine(Path.GetTempPath(), "pc-shell-" + Guid.NewGuid().ToString("N"), "profile.json");

    [Fact]
    public void InitialLanguageIndex_FollowsTheService()
    {
        var loc = new LocalizationService("ru");
        using var curves = new AxisCurvesViewModel(loc, null, TempProfile());
        Assert.Equal(2, new ShellViewModel(loc, curves).SelectedLanguageIndex);
    }

    [Fact]
    public void PickingALanguage_SwitchesTheServiceAndNotifiesTheSaveCallback()
    {
        var loc = new LocalizationService("en");
        using var curves = new AxisCurvesViewModel(loc, null, TempProfile());
        string? saved = null;
        var shell = new ShellViewModel(loc, curves, tag => saved = tag);

        shell.SelectedLanguageIndex = 1;

        Assert.Equal("pt-BR", loc.LanguageTag);
        Assert.Equal("pt-BR", saved);
    }

    [Fact]
    public void OutOfRangeIndex_IsIgnored()
    {
        var loc = new LocalizationService("en");
        using var curves = new AxisCurvesViewModel(loc, null, TempProfile());
        var shell = new ShellViewModel(loc, curves);

        shell.SelectedLanguageIndex = 7;
        shell.SelectedLanguageIndex = -1;

        Assert.Equal(0, shell.SelectedLanguageIndex);
        Assert.Equal("en", loc.LanguageTag);
    }
}
