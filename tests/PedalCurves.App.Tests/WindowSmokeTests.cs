using System.IO;
using System.Windows;
using System.Windows.Threading;
using PedalCurves.App.Localization;
using PedalCurves.App.ViewModels;
using PedalCurves.App.Views;

namespace PedalCurves.App.Tests;

/// <summary>Constructs and shows the real window: XAML, style or binding errors surface here instead of at launch.</summary>
[Collection("WpfSta")]
public sealed class WindowSmokeTests
{
    private static void PumpMs(int ms)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher.CurrentDispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(ms),
        };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            frame.Continue = false;
        };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("pt-BR")]
    [InlineData("ru")]
    public void MainWindow_ShowsInEveryLanguage(string language)
    {
        StaTestHost.Run(() =>
        {
            string path = Path.Combine(Path.GetTempPath(), "pc-smoke-" + Guid.NewGuid().ToString("N"), "profile.json");
            var loc = new LocalizationService(language);
            using var curves = new AxisCurvesViewModel(loc, null, path);
            var shell = new ShellViewModel(loc, curves);
            var window = new MainWindow { DataContext = shell };

            window.Show();
            curves.Activate();
            PumpMs(500);

            Assert.True(window.IsVisible);
            Assert.Equal(language, loc.LanguageTag);

            shell.SelectedLanguageIndex = 1;
            PumpMs(100);
            Assert.Equal("pt-BR", loc.LanguageTag);

            curves.Deactivate();
            window.Close();
        });
    }

    [Fact]
    public void TextInputDialog_EnablesConfirmOnlyForValidNames()
    {
        StaTestHost.Run(() =>
        {
            var dialog = new TextInputDialog("t", "l", "", "OK", "Cancel", errorText: "bad", validator: n => n != "taken");
            var apply = (System.Windows.Controls.Button)dialog.FindName("ApplyButton")!;
            var box = (System.Windows.Controls.TextBox)dialog.FindName("NameBox")!;

            Assert.False(apply.IsEnabled);
            box.Text = "taken";
            Assert.False(apply.IsEnabled);
            box.Text = "  Mine ";
            Assert.True(apply.IsEnabled);
        });
    }
}
