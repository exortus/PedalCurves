using System.Reflection;

namespace PedalCurves.App;

public static class AppInfo
{
    public const string Name = "Pedal Curves";

    /// <summary>Semantic version from the project file, without the build metadata suffix.</summary>
    public static string Version
    {
        get
        {
            string? informational = typeof(AppInfo).Assembly
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            if (string.IsNullOrWhiteSpace(informational))
            {
                return "0.0.0";
            }

            int plus = informational.IndexOf('+');
            return plus >= 0 ? informational[..plus] : informational;
        }
    }
}
