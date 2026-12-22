using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PedalCurves.App.ViewModels;

namespace PedalCurves.App.Views;

/// <summary>One pedal (brake or throttle) of the axis-curves page; DataContext is an <see cref="AxisChannelViewModel"/>.</summary>
public partial class AxisChannelPanel : UserControl
{
    public static readonly DependencyProperty AccentProperty = DependencyProperty.Register(
        nameof(Accent), typeof(Brush), typeof(AxisChannelPanel),
        new FrameworkPropertyMetadata(Brushes.Lime));

    public AxisChannelPanel()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => WireEditor();
        WireEditor();
    }

    /// <summary>Colour of the panel's stripe, bars and curve.</summary>
    public Brush Accent
    {
        get => (Brush)GetValue(AccentProperty);
        set => SetValue(AccentProperty, value);
    }

    private void WireEditor()
    {
        Editor.PointCommitRequested = (index, value) =>
            (DataContext as AxisChannelViewModel)?.TryCommitCurvePoint(index, value) ?? false;
    }
}
