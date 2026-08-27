using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using ZaparoBar.Controls;
using ZaparoBar.Metrics;
using ZaparoBar.Native;
using ZaparoBar.Settings;
using ZaparoBar.Shortcuts;
using ZaparoBar.Startup;
using ZaparoBar.Updates;

using Strings = ZaparoBar.Localization.Language;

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
            _dock.ScreenDeviceName = AppSettings.Current.DockScreenDeviceName;
            _dock.Dock(AppBarEdge.Bottom, StripThickness);
            _clipboard.Start();
            RegisterHotkeys();
        };

        StartWithWindowsMenuItem.IsChecked = StartupRegistration.IsEnabled;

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

            // Said once, on the strip, rather than in a dialog that has to be dismissed before
            // the bar can be used at all.
            if (AppSettings.LoadError is { } error) ShowStatus(error);

            _ = CheckForUpdateAsync();
        };

        // A double-click used to open a detail window. The strip now shows everything that
        // window did, so the gesture goes where the remaining choices are.
        MouseLeftButtonUp += (_, e) =>
        {
            if (e.ChangedButton == MouseButton.Left && e.ClickCount == 2) OnSettings(this, e);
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
        AppSettings settings = AppSettings.Current;

        _hotkeys.UnregisterAll();
        _hotkeys.Register(Hotkey.Parse(settings.ScreenshotHotkey, DefaultScreenshotKey),
            () => _ = RunScreenshotAsync());
        _hotkeys.Register(Hotkey.Parse(settings.TextCaptureHotkey, DefaultTextCaptureKey),
            () => _ = RunTextCaptureAsync());
        _hotkeys.Register(Hotkey.Parse(settings.ClipboardHotkey, DefaultClipboardKey),
            ShowClipboardMenu);

        ScreenshotMenuItem.InputGestureText = settings.ScreenshotHotkey;
        TextCaptureMenuItem.InputGestureText = settings.TextCaptureHotkey;
        ClipboardMenuItem.InputGestureText = settings.ClipboardHotkey;

        if (_hotkeys.Rejected.Count > 0)
            ShowStatus(Strings.Format("L_StatusKeysTaken", string.Join(", ", _hotkeys.Rejected)));
    }

    private static readonly Hotkey DefaultScreenshotKey = new(ModifierKeys.None, Key.F8);
    private static readonly Hotkey DefaultTextCaptureKey = new(ModifierKeys.None, Key.F9);
    private static readonly Hotkey DefaultClipboardKey = new(ModifierKeys.Control | ModifierKeys.Shift, Key.V);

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
        ThemeMode = ShellTheme.Current;

        // Whatever else is open belongs to the same app and follows the same side of the split.
        if (_settingsWindow is not null) _settingsWindow.ThemeMode = ThemeMode;

        // Brushes changed underneath the graphs; their fills are derived from them.
        LevelBrushes.InvalidateRamp();
        foreach (Sparkline graph in Graphs) graph.ApplyAreaFill();
    }

    private void OnMetrics(object? sender, MetricsSnapshot snapshot)
    {
        ShowLoad(snapshot.CpuTotalPercent, CpuText, CpuGraph);
        ShowLoad(snapshot.Memory.UsedPercent, MemoryText, MemoryGraph);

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

        ShowRate(snapshot.Network.DownloadBytesPerSecond, "AccentFillColorDefaultBrush",
            DownloadText, DownloadGraph);
        ShowRate(snapshot.Network.UploadBytesPerSecond, "SystemFillColorSuccessBrush",
            UploadText, UploadGraph);
    }

    /// <summary>
    /// A transfer rate carries its own colour: the number and its graph both slide from accent
    /// to red as the link fills, and stay red past the ceiling.
    /// </summary>
    /// <summary>
    /// One bar per fixed drive, rebuilt only when the set of drives changes — a USB disk
    /// arriving is rare, a percentage moving is every tick, and rebuilding on every tick would
    /// throw away the tooltip the mouse is sitting on.
    /// </summary>
    private void ShowDisks(IReadOnlyList<DiskSample> disks)
    {
        if (!DriveLettersMatch(disks))
        {
            DiskPanel.Children.Clear();
            foreach (DiskSample disk in disks) DiskPanel.Children.Add(BuildDiskBar(disk));
        }

        for (int i = 0; i < disks.Count && i < DiskPanel.Children.Count; i++)
        {
            if (DiskPanel.Children[i] is not Border bar || bar.Child is not Grid inner) continue;

            var fill = (Rectangle)inner.Children[0];
            var value = (TextBlock)inner.Children[2];

            double used = Math.Clamp(disks[i].UsedPercent / 100.0, 0, 1);

            fill.Width = DiskBarWidth * used;

            // Green while there is room, red when there is not: the colour is the reading, and
            // the number inside only says it precisely.
            fill.Fill = LevelBrushes.Cylinder(LevelBrushes.FillColour(this, disks[i].UsedPercent));

            value.Text = $"{disks[i].UsedPercent:0}%";

            bar.ToolTip = $"{disks[i].Letter} — {Format.Size(disks[i].FreeBytes)} free "
                + $"of {Format.Size(disks[i].TotalBytes)}";
        }
    }

    private const double DiskBarWidth = 82;
    private const double DiskBarHeight = 34;

    private bool DriveLettersMatch(IReadOnlyList<DiskSample> disks)
    {
        if (DiskPanel.Children.Count != disks.Count) return false;

        for (int i = 0; i < disks.Count; i++)
        {
            if (DiskPanel.Children[i] is not Border { Child: Grid inner }) return false;
            if (((TextBlock)inner.Children[1]).Text != disks[i].Letter) return false;
        }

        return true;
    }

    /// <summary>
    /// The whole tile is the gauge: a rounded trough with the drive letter at its left edge, the
    /// percentage across its middle, and the fill rising behind both. Two lines of text above a
    /// hairline bar said the same thing three times in a strip that has room for one.
    /// </summary>
    private Border BuildDiskBar(DiskSample disk)
    {
        var inner = new Grid();

        inner.Children.Add(new Rectangle
        {
            Height = DiskBarHeight,
            RadiusX = DiskCorner,
            RadiusY = DiskCorner,
            HorizontalAlignment = HorizontalAlignment.Left
        });

        inner.Children.Add(Ink(disk.Letter, 13, HorizontalAlignment.Left, new Thickness(7, 0, 0, 0)));
        inner.Children.Add(Ink($"{disk.UsedPercent:0}%", 17, HorizontalAlignment.Center, default));

        var bar = new Border
        {
            Width = DiskBarWidth,
            Height = DiskBarHeight,
            CornerRadius = new CornerRadius(DiskCorner),
            Margin = new Thickness(0, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = Cursors.Hand,
            // Rounded ends on the trough, and the fill clipped to the same shape.
            ClipToBounds = true,
            // The empty part is a hole, not a second reading: dark, matte, and quiet enough that
            // the eye goes to the coloured half without being told to.
            Background = LevelBrushes.Groove(TroughColour),
            Child = inner
        };

        bar.MouseLeftButtonUp += (_, _) => Launcher.OpenFolder(disk.Letter + "\\");
        return bar;
    }

    private const double DiskCorner = 6;

    /// <summary>The surface the trough is cut into, taken from the theme every time it is asked for.</summary>
    private Color TroughColour =>
        FindResource("SolidBackgroundFillColorBaseBrush") is SolidColorBrush surface
            ? LevelBrushes.Sink(surface.Color)
            : Color.FromRgb(0x2A, 0x2D, 0x31);

    /// <summary>
    /// Dark text with a light halo. The boundary between trough and fill runs straight through
    /// these digits and moves as the disk fills, so no single flat colour can be relied on to
    /// contrast with what is behind it — the halo is what makes one ink colour work on both.
    /// </summary>
    private static TextBlock Ink(string text, double size, HorizontalAlignment alignment, Thickness margin) =>
        new()
        {
            Text = text,
            FontSize = size,
            FontWeight = FontWeights.SemiBold,
            Foreground = DiskInk,
            HorizontalAlignment = alignment,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = margin,
            Effect = TextHalo
        };

    private static readonly SolidColorBrush DiskInk = Frozen(Color.FromRgb(0x14, 0x16, 0x18));

    private static readonly System.Windows.Media.Effects.DropShadowEffect TextHalo = FrozenHalo();

    private static System.Windows.Media.Effects.DropShadowEffect FrozenHalo()
    {
        var halo = new System.Windows.Media.Effects.DropShadowEffect
        {
            Color = Colors.White,
            ShadowDepth = 0,
            BlurRadius = 7,
            Opacity = 1.0
        };

        halo.Freeze();
        return halo;
    }

    private static SolidColorBrush Frozen(Color colour)
    {
        var brush = new SolidColorBrush(colour);
        brush.Freeze();
        return brush;
    }

    /// <summary>
    /// Anything measured as "how full" — processor, memory, a disk — is coloured on one scale:
    /// green while there is room, amber as it tightens, red when there is none. Three readings
    /// that mean the same thing should not each have their own palette.
    /// </summary>
    private void ShowLoad(double percent, TextBlock text, Sparkline graph)
    {
        var brush = new SolidColorBrush(LevelBrushes.FillColour(this, percent));
        brush.Freeze();

        text.Text = $"{Format.Percent(percent)} %";
        text.Foreground = brush;

        graph.SetStrokeBrush(brush);
        graph.Push(percent);
    }

    /// <summary>
    /// A rate carries the colour of its direction, not of a grade. Download and upload measure
    /// flow, and there is no such thing as too much of it — colouring a fast transfer red said
    /// "problem" about the one thing on this strip that never is. How fast it is going is what
    /// the number and the graph are for.
    /// </summary>
    private void ShowRate(double bytesPerSecond, string brushKey, TextBlock text, Sparkline graph)
    {
        text.Text = Format.Rate(bytesPerSecond);
        LevelBrushes.Apply(text, ForegroundProperty, brushKey);
        graph.SetStrokeKey(brushKey);
        graph.Push(bytesPerSecond);
    }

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

    private void OnSettingsChanged(object? sender, EventArgs e)
    {
        ApplySettings();

        // A changed key has to be claimed again; unchanged ones are simply re-registered.
        if (!_dock.IsDocked) return;

        RegisterHotkeys();

        // Moving to another monitor is a re-dock: the shell has to give back the band it
        // reserved on the old one before it will reserve one here.
        if (_dock.ScreenDeviceName != AppSettings.Current.DockScreenDeviceName)
        {
            _dock.ScreenDeviceName = AppSettings.Current.DockScreenDeviceName;
            _dock.Redock();
        }
    }

    /// <summary>
    /// Said once on the strip and then forgotten. An update is worth knowing about; it is not
    /// worth a dialog in front of whatever the machine was being used for.
    /// </summary>
    private async Task CheckForUpdateAsync()
    {
        if (!AppSettings.Current.CheckForUpdates) return;

        Version? latest = await UpdateCheck.LatestAsync();
        if (latest is null || latest <= UpdateCheck.Current) return;

        ShowStatus(Strings.Format("L_StatusUpdate",
            $"{latest.Major}.{latest.Minor}.{latest.Build}"));
    }

    /// <summary>About is a tab in Settings, so this opens that window on it.</summary>
    private void OnAbout(object sender, RoutedEventArgs e)
    {
        OnSettings(sender, e);
        _settingsWindow?.ShowAbout();
    }


    /// <summary>
    /// Anything Explorer can hand over is something the strip can open later, so the only drops
    /// refused are the ones carrying no files at all.
    /// </summary>
    private void OnStripDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(ShortcutDragFormat) ? DragDropEffects.Move
            : e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Link
            : DragDropEffects.None;

        e.Handled = true;
    }

    /// <summary>A pinned button being dragged carries its own path, not a file drop.</summary>
    private const string ShortcutDragFormat = "ZaparoBarPinnedShortcut";

    private void OnStripDrop(object sender, DragEventArgs e)
    {
        // A pinned button dropped on the bar itself, rather than on a neighbour, means "put it
        // last" — the one place a drop cannot name a target.
        if (e.Data.GetData(ShortcutDragFormat) is string dragged)
        {
            List<PinnedShortcut> pinned = AppSettings.Current.Shortcuts;
            if (pinned.Count > 0) PinnedShortcuts.Move(dragged, pinned[^1].Path);
            BuildShortcuts();
            return;
        }

        if (e.Data.GetData(DataFormats.FileDrop) is not string[] paths) return;

        int added = PinnedShortcuts.Add(paths);

        // Dropping something on the strip is a request to see it there. With the row switched
        // off the icon would land in a collapsed panel, and the whole gesture would look like
        // it had done nothing at all.
        if (added > 0 && !AppSettings.Current.ShowShortcuts)
        {
            AppSettings.Current.ShowShortcuts = true;
            AppSettings.Current.Save();
            ApplySettings();
        }

        BuildShortcuts();

        ShowStatus(added switch
        {
            0 => Strings.Get("L_StatusAlreadyPinned"),
            1 => Strings.Format("L_StatusPinned", PinnedShortcuts.DefaultLabel(paths[0])),
            _ => Strings.Format("L_StatusPinnedMany", added)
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

        // Dragging a pinned button reorders it; dropping it on another one takes that place.
        // The press point is kept so that a click stays a click: without a threshold, the
        // shake of a hand between button-down and button-up starts a drag, and the button
        // never opens what it points at.
        Point press = default;
        button.PreviewMouseLeftButtonDown += (_, e) => press = e.GetPosition(this);

        button.PreviewMouseMove += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed) return;

            Vector moved = e.GetPosition(this) - press;
            if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance
                && Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance) return;

            DragDrop.DoDragDrop(button,
                new DataObject(ShortcutDragFormat, shortcut.Path), DragDropEffects.Move);
        };

        button.AllowDrop = true;
        button.DragOver += (_, e) =>
        {
            // Only a reordering drag is this button's own business. A file dragged in from
            // Explorer belongs to the strip behind it, so it is left unhandled and bubbles
            // there — otherwise the row of icons becomes a dead zone that refuses drops.
            if (!e.Data.GetDataPresent(ShortcutDragFormat)) return;

            e.Effects = DragDropEffects.Move;
            e.Handled = true;
        };

        button.Drop += (_, e) =>
        {
            if (e.Data.GetData(ShortcutDragFormat) is not string dragged) return;

            PinnedShortcuts.Move(dragged, shortcut.Path);
            BuildShortcuts();
            e.Handled = true;
        };

        var remove = new MenuItem { Header = Strings.Format("L_MenuRemove", shortcut.Label) };
        remove.Click += (_, _) =>
        {
            PinnedShortcuts.Remove(shortcut.Path);
            BuildShortcuts();
            ShowStatus(Strings.Format("L_StatusUnpinned", shortcut.Label));
        };

        var open = new MenuItem { Header = Strings.Get("L_MenuOpenFolder") };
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
        ShowStatus(Strings.Get("L_StatusClipboardCleared"));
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
            menu.Items.Add(new MenuItem { Header = Strings.Get("L_ClipboardEmpty"), IsEnabled = false });
        }
        else
        {
            foreach (string entry in _clipboard.Entries)
            {
                string captured = entry; // the closure below outlives the loop variable
                var item = new MenuItem { Header = ClipboardHistory.Preview(captured) };
                item.Click += (_, _) =>
                {
                    ShowStatus(Strings.Get(_clipboard.Restore(captured)
                        ? "L_StatusRestored"
                        : "L_StatusClipboardBusy"));
                };
                menu.Items.Add(item);
            }

            // Clearing the history belongs beside the history, not in the strip's own menu:
            // it is the one thing you want at the moment you are looking at what is in it.
            menu.Items.Add(new Separator());

            var clear = new MenuItem { Header = Strings.Get("L_ClearClipboardHistory") };
            clear.Click += OnClearClipboardHistory;
            menu.Items.Add(clear);
        }

        // Without the foreground window the menu refuses to close on click-away, and a menu
        // that will not go away is worse than no menu.
        Activate();

        _clipboardMenu = menu;
        menu.Closed += (_, _) => _clipboardMenu = null;
        menu.IsOpen = true;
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
