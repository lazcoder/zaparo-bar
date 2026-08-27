using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using System.Windows.Media.Imaging;
using ZaparoBar.Localization;
using ZaparoBar.Native;
using ZaparoBar.Settings;
using ZaparoBar.Shortcuts;

using Strings = ZaparoBar.Localization.Language;

namespace ZaparoBar;

/// <summary>
/// The strip's own switchboard: which readouts and buttons it carries, and where a capture goes.
/// Every control writes straight through to <see cref="AppSettings"/>, so there is no OK button
/// to forget and no half-applied state to reason about.
/// </summary>
public partial class SettingsWindow : Window
{
    private readonly AppSettings _settings = AppSettings.Current;

    /// <summary>
    /// The settings as they were when this window opened. Changes are applied live so the bar
    /// shows them, which means leaving without saving has to put this back.
    /// </summary>
    private readonly AppSettings _opened = AppSettings.Current.Clone();

    private bool _saved;

    /// <summary>Set while the boxes are being filled, so loading them is not mistaken for editing.</summary>
    private bool _loading;

    public SettingsWindow()
    {
        InitializeComponent();

        // The strip follows the taskbar rather than the app theme; its own settings window has
        // to do the same, or the two look like different programs.
        ThemeMode = ShellTheme.Current;

        Load();

        // Closing by the title bar's X is not saving either — same undo as Cancel.
        Closing += (_, _) =>
        {
            if (!_saved) _settings.RestoreFrom(_opened);
        };
    }

    private void Load()
    {
        _loading = true;

        DisksCheck.IsChecked = _settings.ShowDisks;
        CpuCheck.IsChecked = _settings.ShowCpu;
        MemoryCheck.IsChecked = _settings.ShowMemory;
        TemperatureCheck.IsChecked = _settings.ShowTemperature;
        NetworkCheck.IsChecked = _settings.ShowNetwork;
        GraphsCheck.IsChecked = _settings.ShowGraphs;

        CommandPromptCheck.IsChecked = _settings.ShowCommandPrompt;
        PowerShellCheck.IsChecked = _settings.ShowPowerShell;
        TunnelCheck.IsChecked = _settings.ShowTunnel;
        ScreenshotCheck.IsChecked = _settings.ShowScreenshot;
        TextCaptureCheck.IsChecked = _settings.ShowTextCapture;
        ClipboardCheck.IsChecked = _settings.ShowClipboard;
        ShortcutsCheck.IsChecked = _settings.ShowShortcuts;
        UpdateCheckBox.IsChecked = _settings.CheckForUpdates;

        UploadCheck.IsChecked = _settings.UploadScreenshots;
        CopyPathsCheck.IsChecked = _settings.CopyPathsAfterCapture;
        RemoteHostBox.Text = _settings.RemoteHost;
        RemoteDirectoryBox.Text = _settings.RemoteDirectory;
        CaptureDirectoryBox.Text = _settings.CaptureFolder;
        LoadLanguages();
        LoadAbout();
        LoadScreens();
        LoadOcrLanguages();
        ScreenshotKeyBox.Text = _settings.ScreenshotHotkey;
        TextCaptureKeyBox.Text = _settings.TextCaptureHotkey;
        ClipboardKeyBox.Text = _settings.ClipboardHotkey;
        TunnelScriptBox.Text = _settings.TunnelScriptPath;

        _loading = false;

        foreach (CheckBox box in Checks) box.Click += (_, _) => Apply();
        foreach (TextBox box in Boxes) box.LostFocus += (_, _) => Apply();
    }

    private CheckBox[] Checks =>
    [
        DisksCheck, CpuCheck, MemoryCheck, TemperatureCheck, NetworkCheck, GraphsCheck,
        CommandPromptCheck, PowerShellCheck, TunnelCheck, ScreenshotCheck, TextCaptureCheck,
        ClipboardCheck, ShortcutsCheck, UpdateCheckBox, UploadCheck, CopyPathsCheck
    ];

    private TextBox[] Boxes =>
        [RemoteHostBox, RemoteDirectoryBox, CaptureDirectoryBox, TunnelScriptBox];

    private void Apply()
    {
        if (_loading) return;

        _settings.ShowDisks = DisksCheck.IsChecked == true;
        _settings.ShowCpu = CpuCheck.IsChecked == true;
        _settings.ShowMemory = MemoryCheck.IsChecked == true;
        _settings.ShowTemperature = TemperatureCheck.IsChecked == true;
        _settings.ShowNetwork = NetworkCheck.IsChecked == true;
        _settings.ShowGraphs = GraphsCheck.IsChecked == true;

        _settings.ShowCommandPrompt = CommandPromptCheck.IsChecked == true;
        _settings.ShowPowerShell = PowerShellCheck.IsChecked == true;
        _settings.ShowTunnel = TunnelCheck.IsChecked == true;
        _settings.ShowScreenshot = ScreenshotCheck.IsChecked == true;
        _settings.ShowTextCapture = TextCaptureCheck.IsChecked == true;
        _settings.ShowClipboard = ClipboardCheck.IsChecked == true;
        _settings.ShowShortcuts = ShortcutsCheck.IsChecked == true;
        _settings.CheckForUpdates = UpdateCheckBox.IsChecked == true;

        _settings.UploadScreenshots = UploadCheck.IsChecked == true;
        _settings.CopyPathsAfterCapture = CopyPathsCheck.IsChecked == true;

        // These may legitimately be cleared: an empty upload target means "do not upload", and an
        // empty capture folder means the default one, which the box then shows back.
        _settings.RemoteHost = RemoteHostBox.Text.Trim();
        _settings.RemoteDirectory = RemoteDirectoryBox.Text.Trim().TrimEnd('/');
        _settings.TunnelScriptPath = TunnelScriptBox.Text.Trim();

        _settings.ScreenshotHotkey = ScreenshotKeyBox.Text.Trim();
        _settings.TextCaptureHotkey = TextCaptureKeyBox.Text.Trim();
        _settings.ClipboardHotkey = ClipboardKeyBox.Text.Trim();

        string folder = CaptureDirectoryBox.Text.Trim();
        _settings.CaptureDirectory = folder == DefaultCaptureFolder ? string.Empty : folder;

        _settings.Save();

        if (!_loading) CaptureDirectoryBox.Text = _settings.CaptureFolder;
    }

    /// <summary>What the folder box shows when nothing is configured, so it can be recognised again.</summary>
    private static string DefaultCaptureFolder => new AppSettings().CaptureFolder;

    /// <summary>Which build this is — read from the assembly, so it cannot drift from what shipped.</summary>
    private void LoadAbout()
    {
        Version? version = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;

        VersionText.Text = version is null
            ? Strings.Get("L_VersionPrefix")
            : $"{Strings.Get("L_VersionPrefix")} {version.Major}.{version.Minor}.{version.Build}";

        LicenceText.Text = "MIT licence · Copyright (c) 2026 Zaparo";
        MarkImage.Source = Asset("zaparo-bar.png");
    }

    private void OnNavigate(object sender, System.Windows.Navigation.RequestNavigateEventArgs e)
    {
        try
        {
            System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception)
        {
            // No browser, no link. Not worth interrupting the window for.
        }

        e.Handled = true;
    }

    /// <summary>
    /// One flag button per language. A flag is not a language — but a two-language picker where
    /// both names are written in their own language, beside their own flag, is read at a glance
    /// by exactly the person who needs it: the one who cannot read the current one.
    /// </summary>
    private void LoadLanguages()
    {
        LanguageList.Items.Clear();

        foreach (LanguageChoice choice in Strings.All)
        {
            bool selected = choice.Tag == Strings.Current;

            var content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(new Image
            {
                Source = Flag(choice.FlagAsset),
                Width = 24,
                Height = 16,
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center
            });

            content.Children.Add(new TextBlock
            {
                Text = choice.Name,
                VerticalAlignment = VerticalAlignment.Center,
                FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal
            });

            var button = new Button
            {
                // The same face the strip's buttons wear, so a language sits in the window as
                // one of its controls rather than as a stray default button.
                Style = (Style)FindResource("FaceButton"),
                Content = content,
                Padding = new Thickness(12, 7, 14, 7),
                Margin = new Thickness(0, 0, 8, 0),
                Focusable = false,
                BorderThickness = new Thickness(selected ? 2 : 1),
                Tag = choice.Tag
            };

            if (selected) button.SetResourceReference(BorderBrushProperty, "AccentFillColorDefaultBrush");

            button.Click += (_, _) =>
            {
                if (choice.Tag == Strings.Current) return;

                Strings.Apply(choice.Tag);
                _settings.Language = choice.Tag;
                _settings.Save();

                // The flags themselves say which one is picked, and the labels around them have
                // just changed language — so this list is the one thing that must redraw.
                LoadLanguages();
        LoadAbout();
            };

            LanguageList.Items.Add(button);
        }
    }

    private static BitmapImage? Flag(string file) => Asset($"flags/{file}");

    /// <summary>
    /// Images live inside the executable, so they are read as resources: a single-file build has
    /// no folder beside it to look in.
    /// </summary>
    private static BitmapImage? Asset(string file)
    {
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.UriSource = new Uri($"pack://application:,,,/assets/{file}");
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// The monitors as they are right now — a list written at build time would be wrong the
    /// first time someone unplugged one.
    /// </summary>
    private void LoadScreens()
    {
        ScreenBox.Items.Clear();
        ScreenBox.Items.Add(new ScreenChoice(string.Empty, "Primary monitor"));

        int index = 1;
        foreach (System.Windows.Forms.Screen screen in System.Windows.Forms.Screen.AllScreens)
        {
            string label = $"Monitor {index++} — {screen.Bounds.Width}×{screen.Bounds.Height}"
                + (screen.Primary ? " (primary)" : "");

            ScreenBox.Items.Add(new ScreenChoice(screen.DeviceName, label));
        }

        foreach (object item in ScreenBox.Items)
        {
            if (item is ScreenChoice choice && choice.DeviceName == _settings.DockScreenDeviceName)
            {
                ScreenBox.SelectedItem = item;
                break;
            }
        }

        ScreenBox.SelectedIndex = ScreenBox.SelectedIndex < 0 ? 0 : ScreenBox.SelectedIndex;
    }

    /// <summary>The recogniser languages installed right now, newest answer every time.</summary>
    private void LoadOcrLanguages()
    {
        OcrLanguageBox.Items.Clear();

        if (!TextRecognizer.IsAvailable)
        {
            OcrLanguageBox.Items.Add("None installed — add one under Windows Settings, Time & language");
            OcrLanguageBox.SelectedIndex = 0;
            OcrLanguageBox.IsEnabled = false;
            return;
        }

        foreach (Windows.Globalization.Language language in TextRecognizer.Available)
        {
            var choice = new OcrChoice(language.LanguageTag, $"{language.DisplayName} ({language.LanguageTag})");
            OcrLanguageBox.Items.Add(choice);

            if (string.Equals(language.LanguageTag, TextRecognizer.CurrentTag, StringComparison.OrdinalIgnoreCase))
                OcrLanguageBox.SelectedItem = choice;
        }

        if (OcrLanguageBox.SelectedIndex < 0 && OcrLanguageBox.Items.Count > 0)
            OcrLanguageBox.SelectedIndex = 0;
    }

    private void OnOcrLanguageChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || OcrLanguageBox.SelectedItem is not OcrChoice choice) return;

        TextRecognizer.Use(choice.Tag);
    }

    private sealed record OcrChoice(string Tag, string Label)
    {
        public override string ToString() => Label;
    }

    private void OnScreenChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || ScreenBox.SelectedItem is not ScreenChoice choice) return;

        _settings.DockScreenDeviceName = choice.DeviceName;
        _settings.Save();
    }

    /// <summary>One row of the monitor list: what to store, and what to show.</summary>
    private sealed record ScreenChoice(string DeviceName, string Label)
    {
        public override string ToString() => Label;
    }

    /// <summary>
    /// A key box records the combination rather than typing into itself. A bare modifier is not
    /// a hotkey, so those are ignored until a real key arrives with them.
    /// </summary>
    private void OnHotkeyBoxKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not TextBox box) return;

        e.Handled = true;

        Key key = e.Key == Key.System ? e.SystemKey : e.Key;

        if (key is Key.Back or Key.Delete)
        {
            box.Text = string.Empty;
            Apply();
            return;
        }

        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift
            or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin or Key.None)
        {
            return;
        }

        box.Text = new Hotkey(Keyboard.Modifiers, key).ToString();
        Apply();
    }

    private void OnBrowseCaptureFolder(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { InitialDirectory = _settings.CaptureFolder };
        if (dialog.ShowDialog(this) != true) return;

        CaptureDirectoryBox.Text = dialog.FolderName;
        Apply();
    }

    private void OnBrowseTunnelScript(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Filter = "Scripts (*.bat;*.cmd;*.ps1;*.exe)|*.bat;*.cmd;*.ps1;*.exe|All files (*.*)|*.*"
        };

        if (dialog.ShowDialog(this) != true) return;

        TunnelScriptBox.Text = dialog.FileName;
        Apply();
    }

    private void OnOpenScreenshotFolder(object sender, RoutedEventArgs e) =>
        Launcher.OpenFolder(ScreenCapture.SaveDirectory);

    /// <summary>Brings the About tab forward, for the menu entry that names it directly.</summary>
    public void ShowAbout()
    {
        if (Tabs.Items.Count > 0) Tabs.SelectedIndex = Tabs.Items.Count - 1;
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        Apply();
        _saved = true;
        Close();
    }

    private void OnCancel(object sender, RoutedEventArgs e) => Close();
}
