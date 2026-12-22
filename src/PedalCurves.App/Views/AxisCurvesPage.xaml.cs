using System.Windows.Controls;

namespace PedalCurves.App.Views;

/// <summary>Pedal curves: brake and throttle read from any game controller, shaped and sent to vJoy.</summary>
public partial class AxisCurvesPage : UserControl
{
    public AxisCurvesPage()
    {
        InitializeComponent();
    }
}
