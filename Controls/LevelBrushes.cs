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

    /// <summary>
    /// A rounded bar reads as a cylinder if it is lit like one: a bright band just below the top
    /// edge, the base colour through the middle, and a darker underside. Three stops and a rounded
    /// rectangle do the whole illusion — no shadows, no layers, nothing to redraw per frame.
    /// </summary>
    public static LinearGradientBrush Cylinder(Color colour)
    {
        if (_cylinders.TryGetValue(colour, out LinearGradientBrush? cached)) return cached;

        var brush = new LinearGradientBrush
        {
            StartPoint = new System.Windows.Point(0, 0),
            EndPoint = new System.Windows.Point(0, 1)
        };

        // Enough highlight to round the bar off, not enough to wash the colour out: the colour
        // is the reading, and a bar lit like chrome stops being one.
        brush.GradientStops.Add(new GradientStop(Shade(colour, 0.30), 0.00));
        brush.GradientStops.Add(new GradientStop(Shade(colour, 0.50), 0.22));
        brush.GradientStops.Add(new GradientStop(colour, 0.58));
        brush.GradientStops.Add(new GradientStop(Shade(colour, -0.30), 1.00));
        brush.Freeze();

        _cylinders[colour] = brush;
        return brush;
    }

    /// <summary>
    /// The surface colour pushed away from the eye — darker on a dark theme, and only slightly
    /// darker on a light one, where going far would turn a groove into a black slot.
    /// </summary>
    public static Color Sink(Color surface)
    {
        double brightness = ((surface.R * 0.30) + (surface.G * 0.59) + (surface.B * 0.11)) / 255;

        return brightness < 0.5
            ? Color.FromRgb((byte)(surface.R + 14), (byte)(surface.G + 15), (byte)(surface.B + 17))
            : Color.FromRgb((byte)(surface.R * 0.86), (byte)(surface.G * 0.87), (byte)(surface.B * 0.89));
    }

    /// <summary>The same trick upside down: a groove the bar appears to sit in.</summary>
    public static LinearGradientBrush Groove(Color colour)
    {
        if (_grooves.TryGetValue(colour, out LinearGradientBrush? cached)) return cached;

        var brush = new LinearGradientBrush
        {
            StartPoint = new System.Windows.Point(0, 0),
            EndPoint = new System.Windows.Point(0, 1)
        };

        // Dark at the top where the wall shades itself, bright along the bottom lip where the
        // light gathers. The lip is what makes it read as a hollow rather than a dark patch, so
        // it is the one part worth overstating.
        brush.GradientStops.Add(new GradientStop(Shade(colour, -0.55), 0.00));
        brush.GradientStops.Add(new GradientStop(Shade(colour, -0.28), 0.45));
        brush.GradientStops.Add(new GradientStop(Shade(colour, 0.10), 0.82));
        brush.GradientStops.Add(new GradientStop(Shade(colour, 0.62), 1.00));
        brush.Freeze();

        _grooves[colour] = brush;
        return brush;
    }

    /// <summary>
    /// Lightens towards silver for a positive amount, darkens towards black for a negative one.
    /// Silver rather than white: a highlight that runs to pure white reads as glare and drags the
    /// colour underneath it towards grey, which is the one thing this bar cannot afford to lose.
    /// </summary>
    private static Color Shade(Color colour, double amount) => amount >= 0
        ? Blend(colour, Silver, amount)
        : Color.FromRgb(
            (byte)(colour.R * (1 + amount)),
            (byte)(colour.G * (1 + amount)),
            (byte)(colour.B * (1 + amount)));

    private static readonly Color Silver = Color.FromRgb(0xC6, 0xCA, 0xD0);

    private static readonly Dictionary<Color, LinearGradientBrush> _cylinders = [];
    private static readonly Dictionary<Color, LinearGradientBrush> _grooves = [];

    /// <summary>
    /// Green until a disk is half empty, amber through the seventies, red at the top. Unlike the
    /// throughput ramp this one starts at "fine" rather than at the accent: free space is good
    /// news until it runs out, and the colour should say so.
    /// </summary>
    public static Color FillColour(FrameworkElement element, double usedPercent)
    {
        Color good = Resolve(element, "SystemFillColorSuccessBrush", Colors.SeaGreen);
        Color caution = Resolve(element, "SystemFillColorCautionBrush", Colors.Goldenrod);
        Color critical = Resolve(element, "SystemFillColorCriticalBrush", Colors.IndianRed);

        double used = Math.Clamp(usedPercent, 0, 100);

        // Quantised, so a disk creeping up by tenths reuses one frozen brush instead of a new
        // one every tick.
        if (used <= 55) return Quantise(good);
        if (used >= 92) return Quantise(critical);

        return used <= 78
            ? Quantise(Blend(good, caution, (used - 55) / 23))
            : Quantise(Blend(caution, critical, (used - 78) / 14));
    }

    private static Color Quantise(Color colour) => Color.FromRgb(
        (byte)(colour.R / 8 * 8), (byte)(colour.G / 8 * 8), (byte)(colour.B / 8 * 8));

    /// <summary>
    /// The ramp colour for a fill level, as a colour rather than a brush — the bar builds its own
    /// gradient from it.
    /// </summary>
    public static Color RampColour(FrameworkElement element, double saturation) =>
        Ramp(element, saturation).Color;

    /// <summary>Drops the cached ramp so the next call re-reads the theme.</summary>
    public static void InvalidateRamp()
    {
        _ramp.Clear();
        _cylinders.Clear();
        _grooves.Clear();
    }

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
