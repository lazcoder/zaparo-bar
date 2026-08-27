using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using ZaparoBar.Settings;
using ZaparoBar.Shortcuts;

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

        UploadCheck.IsChecked = _settings.UploadScreenshots;
        CopyPathsCheck.IsChecked = _settings.CopyPathsAfterCapture;
        RemoteHostBox.Text = _settings.RemoteHost;
        RemoteDirectoryBox.Text = _settings.RemoteDirectory;
        CaptureDirectoryBox.Text = _settings.CaptureFolder;
        TunnelScriptBox.Text = _settings.TunnelScriptPath;

        _loading = false;

        foreach (CheckBox box in Checks) box.Click += (_, _) => Apply();
        foreach (TextBox box in Boxes) box.LostFocus += (_, _) => Apply();
    }

    private CheckBox[] Checks =>
    [
        DisksCheck, CpuCheck, MemoryCheck, TemperatureCheck, NetworkCheck, GraphsCheck,
        CommandPromptCheck, PowerShellCheck, TunnelCheck, ScreenshotCheck, TextCaptureCheck,
        ClipboardCheck, ShortcutsCheck, UploadCheck, CopyPathsCheck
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

        _settings.UploadScreenshots = UploadCheck.IsChecked == true;
        _settings.CopyPathsAfterCapture = CopyPathsCheck.IsChecked == true;

        // These may legitimately be cleared: an empty upload target means "do not upload", and an
        // empty capture folder means the default one, which the box then shows back.
        _settings.RemoteHost = RemoteHostBox.Text.Trim();
        _settings.RemoteDirectory = RemoteDirectoryBox.Text.Trim().TrimEnd('/');
        _settings.TunnelScriptPath = TunnelScriptBox.Text.Trim();

        string folder = CaptureDirectoryBox.Text.Trim();
        _settings.CaptureDirectory = folder == DefaultCaptureFolder ? string.Empty : folder;

        _settings.Save();

        if (!_loading) CaptureDirectoryBox.Text = _settings.CaptureFolder;
    }

    /// <summary>What the folder box shows when nothing is configured, so it can be recognised again.</summary>
    private static string DefaultCaptureFolder => new AppSettings().CaptureFolder;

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

    private void OnSave(object sender, RoutedEventArgs e)
    {
        Apply();
        _saved = true;
        Close();
    }

    private void OnCancel(object sender, RoutedEventArgs e) => Close();
}
