using System.IO;
using PedalCurves.App.Settings;

namespace PedalCurves.App.Tests;

public sealed class AppSettingsTests
{
    private static string TempFile() =>
        Path.Combine(Path.GetTempPath(), "pc-settings-" + Guid.NewGuid().ToString("N"), "settings.json");

    [Fact]
    public void MissingFile_GivesDefaults() => Assert.Null(AppSettingsStore.Load(TempFile()).Language);

    [Fact]
    public void SaveThenLoad_RoundTrips()
    {
        string path = TempFile();
        Assert.True(AppSettingsStore.Save(new AppSettings { Language = "pt-BR" }, path));
        Assert.Equal("pt-BR", AppSettingsStore.Load(path).Language);
    }

    [Fact]
    public void DamagedFile_GivesDefaultsWithoutThrowing()
    {
        string path = TempFile();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "{ not json");
        Assert.Null(AppSettingsStore.Load(path).Language);
    }
}
