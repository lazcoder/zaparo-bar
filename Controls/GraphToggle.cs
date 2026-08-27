using System.Windows;
using System.Windows.Input;

namespace ZaparoBar.Controls;

/// <summary>
/// Makes a readout the switch for its own graph. Drawing a sparkline sixty times a minute is
/// not free on a slow processor, and this is a monitor — being able to turn the cost off, per
/// gauge, is part of what it measures. The graded colour stays on the number either way.
/// </summary>
public static class GraphToggle
{
    public static void Bind(FrameworkElement readout, Sparkline graph)
    {
        readout.Cursor = Cursors.Hand;
        readout.ToolTip = "Click to show or hide this graph";

        readout.MouseLeftButtonUp += (_, e) =>
        {
            bool showing = graph.Visibility == Visibility.Visible;
            graph.Visibility = showing ? Visibility.Collapsed : Visibility.Visible;

            // Coming back from hidden, the graph missed every frame it was away for.
            if (!showing) graph.InvalidateVisual();

            // Otherwise the click also reaches the window, which reads it as "open the detail view".
            e.Handled = true;
        };
    }
}
