using System.IO;
using System.Text;
using System.Text.Json;

namespace PedalCurves.App.Settings;

/// <summary>Shell settings kept next to the profile: only the interface language for now.</summary>
public sealed class AppSettings
{
    /// <summary>One of the supported language tags; null until the user picks one (the system language is used).</summary>
    public string? Language { get; set; }
}

public static class AppSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static string DefaultPath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PedalCurves", "settings.json");

    /// <summary>Never throws: a missing or damaged file gives default settings.</summary>
    public static AppSettings Load(string? path = null)
    {
        string fullPath = path ?? DefaultPath;
        try
        {
            if (!File.Exists(fullPath))
            {
                return new AppSettings();
            }

            return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(fullPath), JsonOptions) ?? new AppSettings();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or NotSupportedException)
        {
            return new AppSettings();
        }
    }

    /// <summary>Atomic write (temp file + replace). Returns false when the disk write failed.</summary>
    public static bool Save(AppSettings settings, string? path = null)
    {
        string fullPath = Path.GetFullPath(path ?? DefaultPath);
        try
        {
            string directory = Path.GetDirectoryName(fullPath) ?? ".";
            Directory.CreateDirectory(directory);
            string temp = fullPath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(settings, JsonOptions), new UTF8Encoding(false));
            File.Move(temp, fullPath, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return false;
        }
    }
}
