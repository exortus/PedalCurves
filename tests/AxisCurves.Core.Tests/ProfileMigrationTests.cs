using System.IO;
using AxisCurves.Core;

namespace AxisCurves.Core.Tests;

public class ProfileMigrationTests
{
    private static string Dir()
    {
        string dir = Path.Combine(Path.GetTempPath(), "axis-migration-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    [Fact]
    public void CopiesTheLegacyProfileWhenTheNewOneIsMissing()
    {
        string dir = Dir();
        string legacy = Path.Combine(dir, "legacy.json");
        string target = Path.Combine(dir, "new", "profile.json");
        AxisProfile profile = AxisProfile.CreateDefault() with { VJoyDeviceId = 3 };
        Assert.True(AxisProfileStore.Save(profile, legacy));

        Assert.True(AxisProfileStore.ImportLegacyIfMissing(target, legacy));
        Assert.Equal(3, AxisProfileStore.Load(target).VJoyDeviceId);
    }

    [Fact]
    public void NeverOverwritesAnExistingProfile()
    {
        string dir = Dir();
        string legacy = Path.Combine(dir, "legacy.json");
        string target = Path.Combine(dir, "profile.json");
        AxisProfileStore.Save(AxisProfile.CreateDefault() with { VJoyDeviceId = 3 }, legacy);
        AxisProfileStore.Save(AxisProfile.CreateDefault() with { VJoyDeviceId = 2 }, target);

        Assert.False(AxisProfileStore.ImportLegacyIfMissing(target, legacy));
        Assert.Equal(2, AxisProfileStore.Load(target).VJoyDeviceId);
    }

    [Fact]
    public void MissingOrDamagedLegacyFile_ReturnsFalse()
    {
        string dir = Dir();
        string target = Path.Combine(dir, "profile.json");
        Assert.False(AxisProfileStore.ImportLegacyIfMissing(target, Path.Combine(dir, "none.json")));

        string damaged = Path.Combine(dir, "damaged.json");
        File.WriteAllText(damaged, "{ nope");
        Assert.False(AxisProfileStore.ImportLegacyIfMissing(target, damaged));
        Assert.False(File.Exists(target));
    }
}
