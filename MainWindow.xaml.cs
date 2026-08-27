using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using ZaparoBar.Controls;
using ZaparoBar.Metrics;
using ZaparoBar.Shortcuts;

namespace ZaparoBar;

/// <summary>The detail view: the same snapshot, with room for history and per-core load.</summary>
public partial class MainWindow : Window
{
    private readonly MetricsService _metrics;
    private readonly List<Border> _coreBars = [];
    private readonly List<LoadLevel> _coreLevels = [];

    public MainWindow(MetricsService metrics)
    {
        _metrics = metrics;
        InitializeComponent();

        BuildCoreBars();
        DescribeMachine();

        GraphToggle.Bind(CpuValueText, CpuGraph);
        GraphToggle.Bind(MemoryValueText, MemoryGraph);
        GraphToggle.Bind(DownloadRateText, DownloadGraph);
        GraphToggle.Bind(UploadRateText, UploadGraph);

        Loaded += (_, _) =>
        {
            foreach (Sparkline graph in Graphs) graph.ApplyAreaFill();
        };

        _metrics.Updated += OnMetrics;
        Closed += (_, _) => _metrics.Updated -= OnMetrics;
    }

    private Sparkline[] Graphs => [CpuGraph, MemoryGraph, DownloadGraph, UploadGraph];

    private void OnCommandPromptClick(object sender, RoutedEventArgs e) => Launcher.OpenCommandPrompt();

    private void OnPowerShellClick(object sender, RoutedEventArgs e) => Launcher.OpenPowerShell();

    private void OnCommandPromptAdmin(object sender, RoutedEventArgs e) =>
        Launcher.OpenCommandPrompt(asAdministrator: true);

    private void OnPowerShellAdmin(object sender, RoutedEventArgs e) =>
        Launcher.OpenPowerShell(asAdministrator: true);

    private void OnAdbTunnelClick(object sender, RoutedEventArgs e) => Launcher.OpenAdbTunnel();

    private async void OnScreenshotClick(object sender, RoutedEventArgs e)
    {
        // The overlay covers the whole desktop, so this window has to be out of the shot.
        Visibility = Visibility.Hidden;
        ScreenshotButton.IsEnabled = false;
        try
        {
            await ScreenCapture.RunAsync(ShowStatus);
        }
        finally
        {
            Visibility = Visibility.Visible;
            ScreenshotButton.IsEnabled = true;
        }
    }

    private void ShowStatus(string message)
    {
        ShortcutStatusText.Text = message;
        ShortcutStatusText.Visibility = Visibility.Visible;
    }

    private void BuildCoreBars()
    {
        for (int i = 0; i < _metrics.CoreCount; i++)
        {
            var track = new Border
            {
                CornerRadius = new CornerRadius(3),
                Margin = new Thickness(i == 0 ? 0 : 3, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Stretch
            };
            track.SetResourceReference(BackgroundProperty, "SubtleFillColorSecondaryBrush");

            var fill = new Border
            {
                CornerRadius = new CornerRadius(3),
                VerticalAlignment = VerticalAlignment.Bottom,
                Height = 0
            };
            fill.SetResourceReference(BackgroundProperty, "AccentFillColorDefaultBrush");

            track.Child = fill;
            _coreBars.Add(fill);
            _coreLevels.Add(LoadLevel.Normal);
            CoreBars.Children.Add(track);
        }
    }

    private void DescribeMachine()
    {
        MemorySample memory = MemoryMonitor.Sample();
        double totalGb = memory.TotalBytes / (1024.0 * 1024 * 1024);

        MachineText.Text = string.Create(CultureInfo.InvariantCulture,
            $"{Environment.MachineName} · {_metrics.CoreCount} logical processors · {totalGb:0.0} GB RAM");

        CpuNameText.Text = ReadProcessorName();
    }

    private static string ReadProcessorName()
    {
        try
        {
            using RegistryKey? key = Registry.LocalMachine.OpenSubKey(
                @"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
            return (key?.GetValue("ProcessorNameString") as string)?.Trim() ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    private void OnMetrics(object? sender, MetricsSnapshot snapshot)
    {
        if (WindowState == WindowState.Minimized) return;

        LoadLevel cpuLevel = Thresholds.Cpu(snapshot.CpuTotalPercent);
        CpuValueText.Text = Format.Percent(snapshot.CpuTotalPercent);
        LevelBrushes.Apply(CpuValueText, ForegroundProperty, LevelBrushes.Text(cpuLevel));
        CpuGraph.SetStrokeKey(LevelBrushes.Graph(cpuLevel));
        CpuGraph.Push(snapshot.CpuTotalPercent);

        double available = Math.Max(0, CoreBars.ActualHeight);
        for (int i = 0; i < _coreBars.Count && i < snapshot.CpuPerCorePercent.Length; i++)
        {
            double core = snapshot.CpuPerCorePercent[i];
            _coreBars[i].Height = available * (core / 100.0);

            // Repointing the brush is cheap but not free, and a core crossing a
            // threshold is rare next to sixty ticks a minute.
            LoadLevel coreLevel = Thresholds.Cpu(core);
            if (coreLevel != _coreLevels[i])
            {
                _coreLevels[i] = coreLevel;
                LevelBrushes.Apply(_coreBars[i], BackgroundProperty, LevelBrushes.Graph(coreLevel));
            }
        }

        MemorySample memory = snapshot.Memory;
        LoadLevel memoryLevel = Thresholds.Memory(memory.UsedPercent);
        MemoryValueText.Text = Format.Percent(memory.UsedPercent);
        LevelBrushes.Apply(MemoryValueText, ForegroundProperty, LevelBrushes.Text(memoryLevel));
        MemoryGraph.SetStrokeKey(LevelBrushes.Graph(memoryLevel));
        MemoryDetailText.Text = $"{Format.Size(memory.UsedBytes)} of {Format.Size(memory.TotalBytes)}";
        MemoryGraph.Push(memory.UsedPercent);

        NetworkSample net = snapshot.Network;
        ShowRate(net.DownloadBytesPerSecond, Thresholds.DownloadCeilingBytesPerSecond,
            DownloadRateText, DownloadGraph);
        ShowRate(net.UploadBytesPerSecond, Thresholds.UploadCeilingBytesPerSecond,
            UploadRateText, UploadGraph);
        DownloadTotalText.Text = $"{Format.Size(net.SessionDownloadBytes)} this session";
        UploadTotalText.Text = $"{Format.Size(net.SessionUploadBytes)} this session";

        UpdateTemperature(snapshot.Temperature);
    }

    /// <summary>
    /// A transfer rate carries its own colour: the number and its graph both slide from accent
    /// to red as the link fills, and stay red past the ceiling.
    /// </summary>
    private void ShowRate(double bytesPerSecond, double ceiling, TextBlock text, Sparkline graph)
    {
        Brush brush = LevelBrushes.Ramp(this, Thresholds.Saturation(bytesPerSecond, ceiling));
        text.Text = Format.Rate(bytesPerSecond);
        text.Foreground = brush;
        graph.SetStrokeBrush(brush);
        graph.Push(bytesPerSecond);
    }

    private void UpdateTemperature(TemperatureSample sample)
    {
        if (sample.Status == TemperatureStatus.Available)
        {
            TemperatureValueText.Text = Format.Percent(sample.Celsius);
            LevelBrushes.Apply(TemperatureValueText, ForegroundProperty, LevelBrushes.Text(sample.Level));
            TemperatureUnitText.Visibility = Visibility.Visible;
            TemperatureNoteText.Visibility = Visibility.Collapsed;
            return;
        }

        TemperatureValueText.Text = "—";
        TemperatureUnitText.Visibility = Visibility.Collapsed;
        TemperatureNoteText.Visibility = Visibility.Visible;
        TemperatureNoteText.Text =
            "No live sensor is being published. Running LibreHardwareMonitor alongside Zaparo Bar makes one available.";
    }
}
