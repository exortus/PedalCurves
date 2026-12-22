using System.Text.Json;

namespace AxisCurves.Core;

/// <summary>Reads and writes <see cref="AxisProfile"/> as JSON. Never throws on a damaged file.</summary>
public static class AxisProfileStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    /// <summary>Where the stand-alone app keeps its profile: %LOCALAPPDATA%\PedalCurves\profile.json.</summary>
    public static string DefaultPath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PedalCurves", "profile.json");

    /// <summary>
    /// Where the "Pedal curves" page of Racing Hub 0.3.0 kept the same profile, so a user who already
    /// configured it there does not have to start over.
    /// </summary>
    public static string LegacyRacingHubPath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "RacingHub", "axis-curves", "profile.json");

    /// <summary>
    /// One-time import: copies the Racing Hub profile when this app has none yet.
    /// Returns true only when a copy was made. Never throws and never overwrites an existing profile.
    /// </summary>
    public static bool ImportLegacyIfMissing(string? path = null, string? legacyPath = null)
    {
        string target = path ?? DefaultPath;
        string legacy = legacyPath ?? LegacyRacingHubPath;
        try
        {
            if (File.Exists(target) || !File.Exists(legacy)) return false;
            // Only import something this version can actually read.
            AxisProfile? parsed = JsonSerializer.Deserialize<AxisProfile>(File.ReadAllText(legacy), JsonOptions);
            if (parsed is null) return false;
            return Save(parsed.Sanitized(), target);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return false;
        }
    }

    public static AxisProfile Load(string? path = null)
    {
        string fullPath = path ?? DefaultPath;
        try
        {
            if (!File.Exists(fullPath)) return AxisProfile.CreateDefault();
            AxisProfile? loaded = JsonSerializer.Deserialize<AxisProfile>(File.ReadAllText(fullPath), JsonOptions);
            return (loaded ?? AxisProfile.CreateDefault()).Sanitized();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            KeepDamagedCopy(fullPath);
            return AxisProfile.CreateDefault();
        }
    }

    /// <summary>Atomic write (temp file + replace). Returns false when the disk write failed.</summary>
    public static bool Save(AxisProfile profile, string? path = null)
    {
        string fullPath = path ?? DefaultPath;
        try
        {
            string? directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            string temp = fullPath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(profile.Sanitized(), JsonOptions));
            File.Move(temp, fullPath, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return false;
        }
    }

    private static void KeepDamagedCopy(string fullPath)
    {
        try
        {
            if (File.Exists(fullPath))
                File.Move(fullPath, fullPath + ".damaged", overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Nothing more to do: the caller falls back to defaults either way.
        }
    }
}
