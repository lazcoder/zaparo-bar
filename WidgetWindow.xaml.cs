using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using ZaparoBar.Controls;
using ZaparoBar.Metrics;
using ZaparoBar.Native;
using ZaparoBar.Settings;
using ZaparoBar.Shortcuts;
using ZaparoBar.Startup;

namespace ZaparoBar;

/// <summary>
/// The strip docked along a screen edge: everything at a glance, nothing to
/// click. The detail window opens from its context menu.
/// </summary>
public partial class WidgetWindow : Window
{
    private const double StripThickness = 60;

    private readonly MetricsService _metrics;
    private readonly AppBarDock _dock;
    private readonly GlobalHotkeys _hotkeys;
    private readonly ClipboardHistory _clipboard;

    private MainWindow? _detailWindow;
    private SettingsWindow? _settingsWindow;
    private DispatcherTimer? _statusTimer;

    /// <summary>Held while the clipboard menu is up, so it is not collected out from under itself.</summary>
    private ContextMenu? _clipboardMenu;

    private bool _busyWithOverlay;

    public WidgetWindow(MetricsService metrics)
    {
        _metrics = metrics;
        InitializeComponent();

        _dock = new AppBarDock(this);
        _hotkeys = new GlobalHotkeys(this);
        _clipboard = new ClipboardHistory(this);

        SourceInitialized += (_, _) =>
        {
            _dock.Dock(AppBarEdge.Bottom, StripThickness);
            _clipboard.Start();
            RegisterHotkeys();
        };

        StartWithWindowsMenuItem.IsChecked = StartupRegistration.IsEnabled;

        // Building an OCR engine takes long enough to be felt, and most sessions never open
        // this submenu, so the list is filled the first time it is asked for.
        OcrLanguageMenuItem.SubmenuOpened += (_, _) => BuildOcrLanguageMenu();

        ApplyShellTheme();
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

        // Direction, not load, is what the two network graphs distinguish, so
        // their colours are fixed rather than graded.
        GraphToggle.Bind(CpuText, CpuGraph);
        GraphToggle.Bind(MemoryText, MemoryGraph);
        GraphToggle.Bind(DownloadText, DownloadGraph);
        GraphToggle.Bind(UploadText, UploadGraph);

        Loaded += (_, _) =>
        {
            foreach (Sparkline graph in Graphs) graph.ApplyAreaFill();
        };

        MouseLeftButtonUp += (_, e) =>
        {
            if (e.ChangedButton == MouseButton.Left && e.ClickCount == 2) ShowDetailWindow();
        };

        _metrics.Updated += OnMetrics;

        DragOver += OnStripDragOver;
        Drop += OnStripDrop;

        ApplySettings();
        AppSettings.Changed += OnSettingsChanged;

        Closed += (_, _) =>
        {
            _metrics.Updated -= OnMetrics;
            AppSettings.Changed -= OnSettingsChanged;
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            _hotkeys.Dispose();
            _clipboard.Dispose();
            _dock.Undock();
        };
    }

    private Sparkline[] Graphs => [CpuGraph, MemoryGraph, DownloadGraph, UploadGraph];

    /// <summary>
    /// The three keys the separate tray tools used to own, now that this strip has taken their
    /// place. A key another app already holds cannot be shared, so the ones that were refused
    /// are named once at startup rather than left to look broken.
    /// </summary>
    private void RegisterHotkeys()
    {
        _hotkeys.Register(ModifierKeys.None, Key.F8, () => _ = RunScreenshotAsync());
        _hotkeys.Register(ModifierKeys.None, Key.F9, () => _ = RunTextCaptureAsync());
        _hotkeys.Register(ModifierKeys.Control | ModifierKeys.Shift, Key.V, ShowClipboardMenu);

        if (_hotkeys.Rejected.Count > 0)
            ShowStatus($"Already taken elsewhere: {string.Join(", ", _hotkeys.Rejected)}");
    }

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category == UserPreferenceCategory.General) Dispatcher.BeginInvoke(ApplyShellTheme);
    }

    /// <summary>
    /// Windows themes apps and the shell separately, and this strip sits in the
    /// shell: docked against the taskbar, a light bar under a dark taskbar looks
    /// like a bug. So it follows the taskbar, not the app setting.
    /// </summary>
    private void ApplyShellTheme()
    {
        object? value = Registry.GetValue(
            @"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize",
            "SystemUsesLightTheme",
            1);

        ThemeMode = value is int light && light == 0 ? ThemeMode.Dark : ThemeMode.Light;

        // Brushes changed underneath the graphs; their fills are derived from them.
        LevelBrushes.InvalidateRamp();
        foreach (Sparkline graph in Graphs) graph.ApplyAreaFill();
    }

    private void OnMetrics(object? sender, MetricsSnapshot snapshot)
    {
        LoadLevel cpuLevel = Thresholds.Cpu(snapshot.CpuTotalPercent);
        CpuText.Text = $"{Format.Percent(snapshot.CpuTotalPercent)} %";
        LevelBrushes.Apply(CpuText, ForegroundProperty, LevelBrushes.Text(cpuLevel));
        CpuGraph.SetStrokeKey(LevelBrushes.Graph(cpuLevel));
        CpuGraph.Push(snapshot.CpuTotalPercent);

        LoadLevel memoryLevel = Thresholds.Memory(snapshot.Memory.UsedPercent);
        MemoryText.Text = $"{Format.Percent(snapshot.Memory.UsedPercent)} %";
        LevelBrushes.Apply(MemoryText, ForegroundProperty, LevelBrushes.Text(memoryLevel));
        MemoryGraph.SetStrokeKey(LevelBrushes.Graph(memoryLevel));
        MemoryGraph.Push(snapshot.Memory.UsedPercent);

        if (snapshot.Temperature.Status == TemperatureStatus.Available)
        {
            TemperatureText.Text = $"{Format.Percent(snapshot.Temperature.Celsius)} °C";
            LevelBrushes.Apply(TemperatureText, ForegroundProperty,
                LevelBrushes.Text(snapshot.Temperature.Level));
        }
        else
        {
            // No sensor means no reading, ever. A permanent em dash is just
            // clutter on a strip this narrow.
            TemperatureSeparator.Visibility = Visibility.Collapsed;
            TemperatureTile.Visibility = Visibility.Collapsed;
            TemperatureTile.Tag = "unavailable";
        }

        ShowDisks(snapshot.Disks);

        ShowRate(snapshot.Network.DownloadBytesPerSecond, Thresholds.DownloadCeilingBytesPerSecond,
            DownloadText, DownloadGraph);
        ShowRate(snapshot.Network.UploadBytesPerSecond, Thresholds.UploadCeilingBytesPerSecond,
            UploadText, UploadGraph);
    }

    /// <summary>
    /// A transfer rate carries its own colour: the number and its graph both slide from accent
    /// to red as the link fills, and stay red past the ceiling.
    /// </summary>
    /// <summary>
    /// One tile per fixed drive, rebuilt only when the set of drives changes — a USB disk
    /// arriving is rare, a percentage moving is every tick, and rebuilding on every tick would
    /// throw away the tooltip the mouse is sitting on.
    /// </summary>
    private void ShowDisks(IReadOnlyList<DiskSample> disks)
    {
        if (!DriveLettersMatch(disks))
        {
            DiskPanel.Children.Clear();
            foreach (DiskSample disk in disks) DiskPanel.Children.Add(BuildDiskTile(disk));
        }

        for (int i = 0; i < disks.Count && i < DiskPanel.Children.Count; i++)
        {
            if (DiskPanel.Children[i] is not StackPanel tile) continue;

            var value = (TextBlock)tile.Children[1];
            value.Text = $"{disks[i].UsedPercent:0} %";
            LevelBrushes.Apply(value, ForegroundProperty,
                LevelBrushes.Text(DiskMonitor.Grade(disks[i].UsedPercent)));

            tile.ToolTip = $"{disks[i].Letter} — {Format.Size(disks[i].FreeBytes)} free "
                + $"of {Format.Size(disks[i].TotalBytes)}";
        }
    }

    private bool DriveLettersMatch(IReadOnlyList<DiskSample> disks)
    {
        if (DiskPanel.Children.Count != disks.Count) return false;

        for (int i = 0; i < disks.Count; i++)
        {
            if (DiskPanel.Children[i] is not StackPanel tile) return false;
            if (((TextBlock)tile.Children[0]).Text != disks[i].Letter) return false;
        }

        return true;
    }

    private StackPanel BuildDiskTile(DiskSample disk)
    {
        var tile = new StackPanel
        {
            Style = (Style)FindResource("Tile"),
            Margin = new Thickness(0, 0, 14, 0),
            Cursor = Cursors.Hand
        };

        tile.Children.Add(new TextBlock { Style = (Style)FindResource("Label"), Text = disk.Letter });
        tile.Children.Add(new TextBlock
        {
            Style = (Style)FindResource("Value"),
            Text = $"{disk.UsedPercent:0} %",
            MinWidth = 46
        });

        // A drive readout that cannot open the drive is a tease.
        tile.MouseLeftButtonUp += (_, _) => Launcher.OpenFolder(disk.Letter + "\\");
        return tile;
    }

    private void ShowRate(double bytesPerSecond, double ceiling, TextBlock text, Sparkline graph)
    {
        Brush brush = LevelBrushes.Ramp(this, Thresholds.Saturation(bytesPerSecond, ceiling));
        text.Text = Format.Rate(bytesPerSecond);
        text.Foreground = brush;
        graph.SetStrokeBrush(brush);
        graph.Push(bytesPerSecond);
    }

    private void ShowDetailWindow()
    {
        if (_detailWindow is null)
        {
            _detailWindow = new MainWindow(_metrics);
            _detailWindow.Closed += (_, _) => _detailWindow = null;
            _detailWindow.Show();
            return;
        }

        if (_detailWindow.WindowState == WindowState.Minimized)
        {
            _detailWindow.WindowState = WindowState.Normal;
        }

        _detailWindow.Activate();
    }

    private void OnDetailedView(object sender, RoutedEventArgs e) => ShowDetailWindow();

    private void OnSettings(object sender, RoutedEventArgs e)
    {
        // One window, brought forward if it is already up: two of them would each save over
        // the other's answer.
        if (_settingsWindow is null)
        {
            // No Owner: the strip is topmost, and an owned window inherits that - which would
            // leave Settings floating over everything with no way to minimise it away.
            _settingsWindow = new SettingsWindow();
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            _settingsWindow.Show();
        }
        else
        {
            _settingsWindow.Activate();
        }
    }

    private void OnSettingsChanged(object? sender, EventArgs e) => ApplySettings();

    /// <summary>
    /// Anything Explorer can hand over is something the strip can open later, so the only drops
    /// refused are the ones carrying no files at all.
    /// </summary>
    private void OnStripDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop)
            ? DragDropEffects.Link
            : DragDropEffects.None;

        e.Handled = true;
    }

    private void OnStripDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] paths) return;

        int added = PinnedShortcuts.Add(paths);
        BuildShortcuts();

        ShowStatus(added switch
        {
            0 => "Already pinned.",
            1 => $"{PinnedShortcuts.DefaultLabel(paths[0])} pinned.",
            _ => $"{added} shortcuts pinned."
        });
    }

    /// <summary>
    /// Rebuilt whole rather than patched: pinning is a click a minute at worst, and the list is
    /// short enough that finding what changed would cost more than redrawing it.
    /// </summary>
    private void BuildShortcuts()
    {
        ShortcutPanel.Children.Clear();

        foreach (PinnedShortcut shortcut in AppSettings.Current.Shortcuts)
            ShortcutPanel.Children.Add(BuildShortcutButton(shortcut));
    }

    private Button BuildShortcutButton(PinnedShortcut shortcut)
    {
        var button = new Button
        {
            Style = (Style)FindResource("StripButton"),
            ToolTip = shortcut.Path,
            MinWidth = 34,
            Padding = new Thickness(6, 4, 6, 4)
        };

        ImageSource? icon = PinnedShortcuts.Icon(shortcut.Path);
        button.Content = icon is null
            ? shortcut.Label
            : new Image { Source = icon, Width = 20, Height = 20, Stretch = Stretch.Uniform };

        button.Click += (_, _) => Launcher.OpenPath(shortcut.Path);

        var remove = new MenuItem { Header = $"Remove {shortcut.Label}" };
        remove.Click += (_, _) =>
        {
            PinnedShortcuts.Remove(shortcut.Path);
            BuildShortcuts();
            ShowStatus($"{shortcut.Label} unpinned.");
        };

        var open = new MenuItem { Header = "Open containing folder" };
        open.Click += (_, _) => Launcher.RevealInExplorer(shortcut.Path);

        button.ContextMenu = new ContextMenu();
        button.ContextMenu.Items.Add(open);
        button.ContextMenu.Items.Add(remove);
        return button;
    }

    /// <summary>
    /// Nothing here stops a reading being taken - the sampler is one timer for every window -
    /// so hiding a tile is a matter of what the strip carries, not what it costs.
    /// </summary>
    private void ApplySettings()
    {
        AppSettings settings = AppSettings.Current;

        DiskPanel.Visibility = Show(settings.ShowDisks);

        Show(CpuTile, settings.ShowCpu);
        CpuGraph.Visibility = Show(settings.ShowCpu && settings.ShowGraphs);

        Show(MemoryTile, settings.ShowMemory, MemorySeparator);
        MemoryGraph.Visibility = Show(settings.ShowMemory && settings.ShowGraphs);

        // The temperature tile is also hidden outright when the machine has no sensor, and that
        // decision wins: a setting cannot conjure a reading.
        if (TemperatureTile.Tag as string != "unavailable")
            Show(TemperatureTile, settings.ShowTemperature, TemperatureSeparator);

        Show(DownloadTile, settings.ShowNetwork, NetworkSeparator);
        Show(UploadTile, settings.ShowNetwork);
        DownloadGraph.Visibility = Show(settings.ShowNetwork && settings.ShowGraphs);
        UploadGraph.Visibility = Show(settings.ShowNetwork && settings.ShowGraphs);

        StripCommandPromptButton.Visibility = Show(settings.ShowCommandPrompt);
        StripPowerShellButton.Visibility = Show(settings.ShowPowerShell);
        StripAdbTunnelButton.Visibility = Show(settings.ShowTunnel);
        StripScreenshotButton.Visibility = Show(settings.ShowScreenshot);
        StripTextCaptureButton.Visibility = Show(settings.ShowTextCapture);
        StripClipboardButton.Visibility = Show(settings.ShowClipboard);

        ShortcutPanel.Visibility = Show(settings.ShowShortcuts);
        BuildShortcuts();
    }

    private static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>A tile and the rule that divides it from the one before travel together.</summary>
    private static void Show(UIElement tile, bool visible, UIElement? separator = null)
    {
        tile.Visibility = Show(visible);
        if (separator is not null) separator.Visibility = Show(visible);
    }

    private void OnCommandPromptClick(object sender, RoutedEventArgs e) => Launcher.OpenCommandPrompt();

    private void OnPowerShellClick(object sender, RoutedEventArgs e) => Launcher.OpenPowerShell();

    private void OnCommandPromptAdmin(object sender, RoutedEventArgs e) =>
        Launcher.OpenCommandPrompt(asAdministrator: true);

    private void OnPowerShellAdmin(object sender, RoutedEventArgs e) =>
        Launcher.OpenPowerShell(asAdministrator: true);

    private void OnAdbTunnelClick(object sender, RoutedEventArgs e) => Launcher.OpenAdbTunnel();

    private async void OnScreenshotClick(object sender, RoutedEventArgs e) => await RunScreenshotAsync();

    private async void OnTextCaptureClick(object sender, RoutedEventArgs e) => await RunTextCaptureAsync();

    private async void OnTextCapture(object sender, RoutedEventArgs e) => await RunTextCaptureAsync();

    private void OnClipboardClick(object sender, RoutedEventArgs e) => ShowClipboardMenu();

    private void OnClipboardHistory(object sender, RoutedEventArgs e) => ShowClipboardMenu();

    private void OnClearClipboardHistory(object sender, RoutedEventArgs e)
    {
        _clipboard.Clear();
        ShowStatus("Clipboard history cleared.");
    }

    private Task RunScreenshotAsync() =>
        RunOverlayAsync(StripScreenshotButton, () => ScreenCapture.RunAsync(ShowStatus));

    private Task RunTextCaptureAsync() =>
        RunOverlayAsync(StripTextCaptureButton, () => TextRecognizer.RunAsync(ShowStatus));

    /// <summary>
    /// Both capture gestures share the same frame. The strip stays on screen through the grab -
    /// it belongs to the desktop like anything else, and hiding it made the bar blink on every
    /// shot - so the only thing guarded here is a second overlay on top of the first, which
    /// would leave the screen dimmed twice with no way back.
    /// </summary>
    private async Task RunOverlayAsync(Button button, Func<Task> work)
    {
        if (_busyWithOverlay) return;
        _busyWithOverlay = true;

        button.IsEnabled = false;
        try
        {
            await work();
        }
        finally
        {
            button.IsEnabled = true;
            _busyWithOverlay = false;
        }
    }

    /// <summary>
    /// The clipboard history, at the mouse. Built fresh each time because its whole content is
    /// the list, and the list changes with every copy.
    /// </summary>
    private void ShowClipboardMenu()
    {
        var menu = new ContextMenu { Placement = PlacementMode.MousePoint };

        if (_clipboard.Entries.Count == 0)
        {
            menu.Items.Add(new MenuItem { Header = "(nothing copied yet)", IsEnabled = false });
        }
        else
        {
            foreach (string entry in _clipboard.Entries)
            {
                string captured = entry; // the closure below outlives the loop variable
                var item = new MenuItem { Header = ClipboardHistory.Preview(captured) };
                item.Click += (_, _) =>
                {
                    ShowStatus(_clipboard.Restore(captured)
                        ? "Back on the clipboard — paste with Ctrl+V."
                        : "The clipboard is held by another app; try again.");
                };
                menu.Items.Add(item);
            }
        }

        // Without the foreground window the menu refuses to close on click-away, and a menu
        // that will not go away is worse than no menu.
        Activate();

        _clipboardMenu = menu;
        menu.Closed += (_, _) => _clipboardMenu = null;
        menu.IsOpen = true;
    }

    /// <summary>
    /// The recogniser languages, which are the ones Windows has a model for — not the ones
    /// merely installed for typing.
    /// </summary>
    private void BuildOcrLanguageMenu()
    {
        OcrLanguageMenuItem.Items.Clear();

        if (!TextRecognizer.IsAvailable)
        {
            OcrLanguageMenuItem.Items.Add(new MenuItem
            {
                Header = "None installed — add one under Settings, Time & language",
                IsEnabled = false
            });
            return;
        }

        foreach (Windows.Globalization.Language language in TextRecognizer.Available)
        {
            string tag = language.LanguageTag;
            var item = new MenuItem
            {
                Header = $"{language.DisplayName}  ({tag})",
                IsCheckable = true,
                IsChecked = string.Equals(tag, TextRecognizer.CurrentTag, StringComparison.OrdinalIgnoreCase)
            };

            item.Click += (_, _) =>
            {
                TextRecognizer.Use(tag);
                ShowStatus($"OCR language: {TextRecognizer.CurrentTag}");
            };

            OcrLanguageMenuItem.Items.Add(item);
        }
    }

    /// <summary>The strip has no room for a message that stays, so it clears itself.</summary>
    private void ShowStatus(string message)
    {
        StripStatusText.Text = message;
        StripStatusText.Visibility = Visibility.Visible;

        _statusTimer ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
        _statusTimer.Tick -= OnStatusExpired;
        _statusTimer.Tick += OnStatusExpired;
        _statusTimer.Stop();
        _statusTimer.Start();
    }

    private void OnStatusExpired(object? sender, EventArgs e)
    {
        _statusTimer?.Stop();
        StripStatusText.Visibility = Visibility.Collapsed;
    }

    private void OnDockBottom(object sender, RoutedEventArgs e) => SetEdge(AppBarEdge.Bottom);

    private void OnDockTop(object sender, RoutedEventArgs e) => SetEdge(AppBarEdge.Top);

    private void SetEdge(AppBarEdge edge)
    {
        DockBottomMenuItem.IsChecked = edge == AppBarEdge.Bottom;
        DockTopMenuItem.IsChecked = edge == AppBarEdge.Top;
        _dock.Dock(edge, StripThickness);
    }

    private void OnStartWithWindows(object sender, RoutedEventArgs e)
    {
        StartupRegistration.Set(StartWithWindowsMenuItem.IsChecked);
        StartWithWindowsMenuItem.IsChecked = StartupRegistration.IsEnabled;
    }

    private void OnExit(object sender, RoutedEventArgs e) => Application.Current.Shutdown();
}
