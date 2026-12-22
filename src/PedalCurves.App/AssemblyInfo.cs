using System.Resources;
using System.Runtime.CompilerServices;
using System.Windows;

[assembly: ThemeInfo(
    ResourceDictionaryLocation.None,            // where theme specific resource dictionaries are located
    ResourceDictionaryLocation.SourceAssembly   // where the generic resource dictionary is located
)]

// The neutral resources (Strings.resx) are English.
[assembly: NeutralResourcesLanguage("en")]

// Test-only hooks (name-prompt override in AxisCurvesViewModel).
[assembly: InternalsVisibleTo("PedalCurves.App.Tests")]
