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
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings();
        }
        catch (Exception)
        {
            // A corrupt file reads as no file: the defaults are always a working strip.
        }

        return new AppSettings();
    }
}
