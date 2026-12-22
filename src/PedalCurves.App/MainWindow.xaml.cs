using System.Windows;
using PedalCurves.App.Views;

namespace PedalCurves.App;

/// <summary>Shell window: header with the language picker and the pedal curves page.</summary>
public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        DarkTitleBar.TryApply(this);
    }
}
