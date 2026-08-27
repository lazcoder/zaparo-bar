using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ZaparoBar.Settings;

/// <summary>One thing dropped onto the strip: where it is, and what to call it.</summary>
public sealed class PinnedShortcut
{
    public string Path { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
}

/// <summary>
/// What the strip shows and where a screenshot goes. Everything here is a choice the strip can
/// be run without — defaults are the strip as it shipped, so a missing or unreadable file is not
/// an error, it is the first run.
/// </summary>
public sealed class AppSettings
{
    // Readouts.
    public bool ShowDisks { get; set; } = true;
    public bool ShowCpu { get; set; } = true;
    public bool ShowMemory { get; set; } = true;
    public bool ShowTemperature { get; set; } = true;
    public bool ShowNetwork { get; set; } = true;
    public bool ShowGraphs { get; set; } = true;

    // Buttons.
    public bool ShowCommandPrompt { get; set; } = true;
    public bool ShowPowerShell { get; set; } = true;
    /// <summary>Off by default: the tunnel needs a script this machine may not have.</summary>
    public bool ShowTunnel { get; set; }
    public bool ShowScreenshot { get; set; } = true;
    public bool ShowTextCapture { get; set; } = true;
    public bool ShowClipboard { get; set; } = true;

    // Shortcuts dropped onto the strip.
    public bool ShowShortcuts { get; set; } = true;
    public List<PinnedShortcut> Shortcuts { get; set; } = [];

    /// <summary>
    /// Interface language ("en", "tr"). Empty means "match Windows if we have that language".
    /// </summary>
    public string Language { get; set; } = string.Empty;

    /// <summary>
    /// The recogniser language tag F9 uses ("tr", "en-US"). Empty means whatever Windows picks
    /// from the user profile, which is the wrong answer for anyone whose screen is not in that
    /// language — hence a setting, in the same file as everything else.
    /// </summary>
    public string OcrLanguage { get; set; } = string.Empty;

    /// <summary>Which monitor the strip docks to, by device name. Empty means the primary one.</summary>
    public string DockScreenDeviceName { get; set; } = string.Empty;

    // Hotkeys, as typed: "F8", "Ctrl+Shift+V". Empty means the key is not claimed at all.
    public string ScreenshotHotkey { get; set; } = "F8";
    public string TextCaptureHotkey { get; set; } = "F9";
    public string ClipboardHotkey { get; set; } = "Ctrl+Shift+V";

    /// <summary>
    /// Ask GitHub for the newest release at startup. On by default, because a tool nobody can
    /// update is a tool that stays broken; off is one checkbox away and then nothing is sent.
    /// </summary>
    public bool CheckForUpdates { get; set; } = true;

    // Screenshots.

    /// <summary>Empty means the default folder — see <see cref="CaptureFolder"/>.</summary>
    public string CaptureDirectory { get; set; } = string.Empty;

    public bool CopyPathsAfterCapture { get; set; } = true;

    /// <summary>
    /// Off, and blank, until someone fills it in: an upload target is a fact about one person's
    /// server, and a wrong one fails on every capture.
    /// </summary>
    public bool UploadScreenshots { get; set; }

    public string RemoteHost { get; set; } = string.Empty;
    public string RemoteDirectory { get; set; } = string.Empty;

    // Tools.

    /// <summary>The script the Tunnel button runs. Empty means there is nothing to run.</summary>
    public string TunnelScriptPath { get; set; } = string.Empty;

    /// <summary>Where captures are written: the configured folder, or Pictures if none is.</summary>
    [JsonIgnore]
    public string CaptureFolder =>
        CaptureDirectory.Trim().Length > 0
            ? CaptureDirectory.Trim()
            : Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Zaparo Bar");

    /// <summary>An upload needs both halves of the address; without them the capture just stays here.</summary>
    [JsonIgnore]
    public bool CanUpload =>
        UploadScreenshots && RemoteHost.Trim().Length > 0 && RemoteDirectory.Trim().Length > 0;

    /// <summary>Raised after any change is saved, so every open window can redraw itself.</summary>
    public static event EventHandler? Changed;

    public static AppSettings Current => _current ??= Load();

    /// <summary>A detached copy, for a dialog that has to be able to put things back.</summary>
    public AppSettings Clone() =>
        JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(this, SerializerOptions))
        ?? new AppSettings();

    /// <summary>Takes every value from <paramref name="other"/> and saves — the undo half of Clone.</summary>
    public void RestoreFrom(AppSettings other)
    {
        ShowDisks = other.ShowDisks;
        ShowCpu = other.ShowCpu;
        ShowMemory = other.ShowMemory;
        ShowTemperature = other.ShowTemperature;
        ShowNetwork = other.ShowNetwork;
        ShowGraphs = other.ShowGraphs;

        ShowCommandPrompt = other.ShowCommandPrompt;
        ShowPowerShell = other.ShowPowerShell;
        ShowTunnel = other.ShowTunnel;
        ShowScreenshot = other.ShowScreenshot;
        ShowTextCapture = other.ShowTextCapture;
        ShowClipboard = other.ShowClipboard;

        ShowShortcuts = other.ShowShortcuts;

        CheckForUpdates = other.CheckForUpdates;
        DockScreenDeviceName = other.DockScreenDeviceName;
        OcrLanguage = other.OcrLanguage;
        Language = other.Language;

        ScreenshotHotkey = other.ScreenshotHotkey;
        TextCaptureHotkey = other.TextCaptureHotkey;
        ClipboardHotkey = other.ClipboardHotkey;

        CaptureDirectory = other.CaptureDirectory;
        CopyPathsAfterCapture = other.CopyPathsAfterCapture;
        UploadScreenshots = other.UploadScreenshots;
        RemoteHost = other.RemoteHost;
        RemoteDirectory = other.RemoteDirectory;
        TunnelScriptPath = other.TunnelScriptPath;

        Save();
    }

    /// <summary>
    /// Writes the file and tells the windows. The write is best-effort: a settings file that
    /// cannot be saved costs this session's choices, not the session.
    /// </summary>
    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, SerializerOptions));
        }
        catch (Exception)
        {
            // Nothing to do about it here, and nothing worth a dialog over.
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Why the settings file was ignored, if it was. Falling back to defaults silently once cost
    /// half an hour of looking for a bug that was a stale copy of the app; the strip now says it.
    /// </summary>
    public static string? LoadError { get; private set; }

    private static AppSettings? _current;

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never
    };

    /// <summary>Beside the OCR language file, in the app's own roaming directory.</summary>
    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Zaparo Bar", "settings.json");

    private static AppSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return new AppSettings();

            AppSettings? loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath));
            if (loaded is not null) return loaded;

            LoadError = "Your settings file is empty — starting from the defaults.";
        }
        catch (Exception ex)
        {
            // A corrupt file still reads as no file, because the defaults are always a working
            // strip. What changes is that this no longer happens quietly.
            LoadError = $"Settings could not be read ({ex.Message}) — using defaults.";
        }

        return new AppSettings();
    }
}
