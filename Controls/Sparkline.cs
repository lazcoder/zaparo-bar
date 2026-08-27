using System.Diagnostics;
using System.Windows;
using System.Windows.Media;

namespace ZaparoBar.Controls;

/// <summary>A fixed-length history strip: filled area under a single line.</summary>
public sealed class Sparkline : FrameworkElement
{
    public static readonly DependencyProperty StrokeProperty =
        DependencyProperty.Register(nameof(Stroke), typeof(Brush), typeof(Sparkline),
            new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FillProperty =
        DependencyProperty.Register(nameof(Fill), typeof(Brush), typeof(Sparkline),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Upper bound of the plot. NaN scales to the tallest value on screen.</summary>
    public static readonly DependencyProperty FixedMaximumProperty =
        DependencyProperty.Register(nameof(FixedMaximum), typeof(double), typeof(Sparkline),
            new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>How many seconds of history the full width represents.</summary>
    public static readonly DependencyProperty WindowSecondsProperty =
        DependencyProperty.Register(nameof(WindowSeconds), typeof(double), typeof(Sparkline),
            new FrameworkPropertyMetadata(90.0, FrameworkPropertyMetadataOptions.AffectsRender));

    private readonly List<(double Seconds, double Value)> _points = [];
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    private string? _strokeKey;

    public Brush Stroke
    {
        get => (Brush)GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    public Brush? Fill
    {
        get => (Brush?)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    public double FixedMaximum
    {
        get => (double)GetValue(FixedMaximumProperty);
        set => SetValue(FixedMaximumProperty, value);
    }

    public double WindowSeconds
    {
        get => (double)GetValue(WindowSecondsProperty);
        set => SetValue(WindowSecondsProperty, value);
    }

    /// <summary>
    /// Plots against elapsed time rather than sample count. A loaded machine
    /// delays the sampler, and this is a monitor for loaded machines: counting
    /// samples would quietly stretch the time axis exactly when it matters.
    /// </summary>
    public void Push(double value)
    {
        double now = _clock.Elapsed.TotalSeconds;
        _points.Add((now, double.IsFinite(value) ? Math.Max(0, value) : 0));

        double cutoff = now - WindowSeconds;
        int stale = 0;
        while (stale < _points.Count - 2 && _points[stale].Seconds < cutoff) stale++;
        if (stale > 0) _points.RemoveRange(0, stale);

        // Hidden by its toggle, the graph draws nothing, and asking for a frame that will not
        // be painted is exactly the work the toggle exists to avoid.
        if (IsVisible) InvalidateVisual();
    }

    /// <summary>
    /// Recolours the line from a theme resource key, keeping the derived area
    /// fill in step. A no-op when the key has not changed, because rebuilding
    /// the gradient every tick would be work for nothing.
    /// </summary>
    public void SetStrokeKey(string resourceKey)
    {
        if (_strokeKey == resourceKey) return;

        _strokeKey = resourceKey;
        LevelBrushes.Apply(this, StrokeProperty, resourceKey);
        ApplyAreaFill();
    }

    /// <summary>
    /// Recolours the line from a brush computed on the fly rather than a theme key — the
    /// network graphs are graded continuously and have no single key to point at.
    /// </summary>
    public void SetStrokeBrush(Brush brush)
    {
        if (ReferenceEquals(Stroke, brush)) return;

        _strokeKey = null;
        Stroke = brush;
        ApplyAreaFill();
    }

    /// <summary>
    /// Derives the area fill from this graph's own stroke colour, so the widget
    /// keeps following the system accent instead of carrying a second palette.
    /// Call once the control is loaded and its brushes have resolved.
    /// </summary>
    public void ApplyAreaFill()
    {
        // The brush behind the key may have changed with the theme.
        if (_strokeKey is not null) LevelBrushes.Apply(this, StrokeProperty, _strokeKey);

        if (Stroke is not SolidColorBrush solid) return;

        Color color = solid.Color;
        var fill = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(0, 1),
            GradientStops =
            [
                new GradientStop(Color.FromArgb(0x66, color.R, color.G, color.B), 0),
                new GradientStop(Color.FromArgb(0x00, color.R, color.G, color.B), 1)
            ]
        };

        fill.Freeze();
        Fill = fill;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth;
        double height = ActualHeight;
        if (width <= 0 || height <= 0 || _points.Count < 2) return;

        double max = FixedMaximum;
        if (double.IsNaN(max))
        {
            max = _points.Max(p => p.Value);
            if (max <= 0) max = 1;
            max *= 1.15; // headroom, so the peak does not touch the top edge
        }

        double now = _clock.Elapsed.TotalSeconds;
        double window = Math.Max(1, WindowSeconds);

        double X(double seconds) => width - (Math.Clamp((now - seconds) / window, 0, 1) * width);
        double Y(double value) => height - (Math.Clamp(value / max, 0, 1) * (height - 1)) - 0.5;

        var geometry = new StreamGeometry();
        using (StreamGeometryContext ctx = geometry.Open())
        {
            ctx.BeginFigure(new Point(X(_points[0].Seconds), height), isFilled: true, isClosed: true);
            foreach ((double seconds, double value) in _points)
            {
                ctx.LineTo(new Point(X(seconds), Y(value)), isStroked: true, isSmoothJoin: true);
            }

            ctx.LineTo(new Point(width, height), isStroked: false, isSmoothJoin: false);
        }

        geometry.Freeze();
        dc.DrawGeometry(Fill, new Pen(Stroke, 1.5) { LineJoin = PenLineJoin.Round }, geometry);
    }
}
