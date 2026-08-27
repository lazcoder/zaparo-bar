using System.Windows;
using System.Windows.Media;
using ZaparoBar.Metrics;

namespace ZaparoBar.Controls;

/// <summary>
/// Maps a grade onto the system's own Fluent semantic brushes, so the colours
/// track the user's theme and accent instead of a palette of our own.
/// </summary>
public static class LevelBrushes
{
    public static string Text(LoadLevel level) => level switch
    {
        LoadLevel.Hot => "SystemFillColorCriticalBrush",
        LoadLevel.Warm => "SystemFillColorCautionBrush",
        _ => "TextFillColorPrimaryBrush"
    };

    public static string Graph(LoadLevel level) => level switch
    {
        LoadLevel.Hot => "SystemFillColorCriticalBrush",
        LoadLevel.Warm => "SystemFillColorCautionBrush",
        _ => "AccentFillColorDefaultBrush"
    };

    /// <summary>
    /// The same three colours the grades use, blended by how saturated a rate is: accent when
    /// idle, caution halfway, critical at the ceiling and beyond. Resolved from the theme every
    /// time, so a theme or accent change is picked up on the next tick.
    /// </summary>
    /// <param name="element">Any element in the tree, used to look the theme brushes up.</param>
    /// <param name="saturation">0..1, from <see cref="Thresholds.Saturation"/>.</param>
    public static SolidColorBrush Ramp(FrameworkElement element, double saturation)
    {
        // Sixteen steps: fine enough that the change reads as gradual, coarse enough that a
        // steady transfer reuses one frozen brush instead of allocating sixty a minute.
        int step = (int)Math.Round(Math.Clamp(saturation, 0, 1) * RampSteps);
        if (_ramp.TryGetValue(step, out SolidColorBrush? cached)) return cached;

        double t = (double)step / RampSteps;
        Color low = Resolve(element, "AccentFillColorDefaultBrush", Colors.SteelBlue);
        Color mid = Resolve(element, "SystemFillColorCautionBrush", Colors.Goldenrod);
        Color high = Resolve(element, "SystemFillColorCriticalBrush", Colors.IndianRed);

        Color blended = t <= 0.5
            ? Blend(low, mid, t * 2)
            : Blend(mid, high, (t - 0.5) * 2);

        var brush = new SolidColorBrush(blended);
        brush.Freeze();
        _ramp[step] = brush;
        return brush;
    }

    /// <summary>Drops the cached ramp so the next call re-reads the theme.</summary>
    public static void InvalidateRamp() => _ramp.Clear();

    private const int RampSteps = 16;

    private static readonly Dictionary<int, SolidColorBrush> _ramp = [];

    private static Color Resolve(FrameworkElement element, string key, Color fallback) =>
        element.TryFindResource(key) is SolidColorBrush brush ? brush.Color : fallback;

    private static Color Blend(Color a, Color b, double t) => Color.FromRgb(
        (byte)Math.Round(a.R + ((b.R - a.R) * t)),
        (byte)Math.Round(a.G + ((b.G - a.G) * t)),
        (byte)Math.Round(a.B + ((b.B - a.B) * t)));

    /// <summary>
    /// Points a brush property at a theme resource, falling back if the theme
    /// does not define that key. An unresolved DynamicResource silently yields a
    /// null brush, which paints nothing — an invisible readout is a worse
    /// failure than a wrongly coloured one.
    /// </summary>
    public static void Apply(FrameworkElement element, DependencyProperty property, string key)
    {
        element.SetResourceReference(
            property,
            element.TryFindResource(key) is null ? "AccentFillColorDefaultBrush" : key);
    }
}
