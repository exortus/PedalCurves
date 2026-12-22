using System.Windows;
using AxisCurves.Core;
using AxisCurves.Devices;
using PedalCurves.App.Localization;
using PedalCurves.App.Settings;
using PedalCurves.App.ViewModels;

namespace PedalCurves.App;

/// <summary>Composition root: single instance -> settings -> localization -> view models -> window.</summary>
public partial class App : Application
{
    private SingleInstanceGuard? _singleInstance;
    private AxisCurvesViewModel? _curves;

    public LocalizationService Localization { get; private set; } = null!;

    protected override void OnStartup(StartupEventArgs e)
    {
        // One process per session: two copies would fight over the same pedals and the same vJoy device.
        if (!SingleInstanceGuard.TryAcquire(out SingleInstanceGuard? guard))
        {
            SingleInstanceGuard.SignalExisting();
            Shutdown();
            return;
        }

        _singleInstance = guard;
        base.OnStartup(e);

        AppSettings settings = AppSettingsStore.Load();
        var localization = new LocalizationService(settings.Language ?? LocalizationService.DetectSystemLanguage());
        Localization = localization;

        Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri(
                SystemParameters.HighContrast
                    ? "pack://application:,,,/Resources/ColorsHC.xaml"
                    : "pack://application:,,,/Resources/Colors.xaml",
                UriKind.Absolute),
        });
        Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/Resources/Typography.xaml", UriKind.Absolute),
        });
        Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/Resources/Controls.xaml", UriKind.Absolute),
        });

        // A profile saved by the pedal-curves page of Racing Hub is copied once (never overwrites).
        AxisProfileStore.ImportLegacyIfMissing();

        _curves = new AxisCurvesViewModel(
            localization,
            () => new AxisCurveEngine(new HidSharpAxisDeviceProvider(), new VJoyJoystick()));
        var shell = new ShellViewModel(localization, _curves, language =>
        {
            settings.Language = language;
            AppSettingsStore.Save(settings);
        });
        _curves.StartupAutoStart();

        var window = new MainWindow { DataContext = shell };
        MainWindow = window;
        window.StateChanged += (_, _) =>
        {
            // Nothing needs live values while minimised: stop polling the UI, keep the output running.
            if (window.WindowState == WindowState.Minimized) _curves.Deactivate();
            else _curves.Activate();
        };
        window.Show();
        _curves.Activate();

        guard!.Listen(() => Dispatcher.BeginInvoke(new Action(ActivateMainWindow)));
    }

    private void ActivateMainWindow()
    {
        if (MainWindow is not { } window)
        {
            return;
        }

        if (window.WindowState == WindowState.Minimized)
        {
            window.WindowState = WindowState.Normal;
        }

        window.Activate();
        window.Focus();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _curves?.Dispose();
        _singleInstance?.Dispose();
        base.OnExit(e);
    }
}
