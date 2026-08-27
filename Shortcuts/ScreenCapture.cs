using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;
using ZaparoBar.Localization;
using ZaparoBar.Settings;

// System.Windows.Media has its own PixelFormat and Point; these files mean the GDI+ ones.
using Point = System.Drawing.Point;
using Rectangle = System.Drawing.Rectangle;

namespace ZaparoBar.Shortcuts;

/// <summary>The outcome of one capture, in the words the status line wants.</summary>
internal readonly record struct CaptureResult(bool Cancelled, string Message);

/// <summary>
/// Grab a region of the screen, write it under <c>ekran\</c>, and hand the same file to the
/// server. The upload is a plain <c>scp</c> — the same command that would be typed by hand.
/// </summary>
internal static class ScreenCapture
{

    /// <summary>
    /// Where the PNGs land. Never beside the executable: an app installed under Program Files
    /// cannot write there, and a portable copy should not scatter files where it was unzipped.
    /// </summary>
    public static string SaveDirectory => AppSettings.Current.CaptureFolder;

    /// <summary>
    /// The whole gesture: overlay, save, upload, each step reported as it happens. Nothing
    /// throws out of here — a failed capture is a line of text, not a lost window.
    /// </summary>
    public static async Task RunAsync(Action<string> report)
    {
        string? file;
        try
        {
            file = Capture();
        }
        catch (Exception ex)
        {
            report(Language.Format("L_StatusCaptureFailed", ex.Message));
            return;
        }

        if (file is null) return;

        AppSettings settings = AppSettings.Current;
        string name = Path.GetFileName(file);

        bool uploaded = false;
        string outcome = Language.Format("L_StatusSaved", name);

        if (settings.CanUpload)
        {
            report(Language.Format("L_StatusUploading", name));
            try
            {
                (uploaded, outcome) = await UploadAsync(file);
            }
            catch (Exception ex)
            {
                outcome = Language.Format("L_StatusScpFailed", name, ex.Message);
            }
        }

        if (settings.CopyPathsAfterCapture && CopyPaths(file, uploaded)) outcome += Language.Get("L_StatusPathsCopied");
        report(outcome);
    }

    /// <summary>
    /// The point of a capture here is to hand it to an agent, and the agent needs a path it can
    /// open: the local one, and the server one when the upload got there. Both go on the
    /// clipboard as separate lines so either can be pasted alone.
    /// </summary>
    private static bool CopyPaths(string file, bool uploaded)
    {
        string text = file;
        if (uploaded)
            text += Environment.NewLine
                + $"{AppSettings.Current.RemoteDirectory}/{Path.GetFileName(file)}";

        try
        {
            System.Windows.Clipboard.SetText(text);
            return true;
        }
        catch
        {
            // A refused clipboard is not worth losing the upload's own message over.
            return false;
        }
    }

    /// <summary>Shows the overlay and saves the selection. Returns the file, or null if cancelled.</summary>
    public static string? Capture()
    {
        Rectangle region;
        using (var overlay = new RegionOverlay())
        {
            if (overlay.ShowDialog() != DialogResult.OK) return null;
            region = overlay.Selection;
        }

        if (region.Width < 4 || region.Height < 4) return null;

        Directory.CreateDirectory(SaveDirectory);
        string file = Path.Combine(SaveDirectory, $"{DateTime.Now:yyyyMMdd_HHmmss}.png");

        using var shot = new Bitmap(region.Width, region.Height, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(shot))
            g.CopyFromScreen(region.Location, Point.Empty, region.Size, CopyPixelOperation.SourceCopy);

        shot.Save(file, ImageFormat.Png);
        return file;
    }

    /// <summary>
    /// scp exits non-zero and says why on stderr; that message is worth more than "upload
    /// failed", so it is carried back rather than swallowed.
    /// </summary>
    public static async Task<(bool Uploaded, string Message)> UploadAsync(string file)
    {
        AppSettings settings = AppSettings.Current;
        string name = Path.GetFileName(file);

        var startInfo = new ProcessStartInfo("scp")
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        startInfo.ArgumentList.Add(file);
        startInfo.ArgumentList.Add($"{settings.RemoteHost}:{settings.RemoteDirectory}/{name}");

        using Process process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("scp did not start.");

        string error = await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();

        if (process.ExitCode == 0) return (true, Language.Format("L_StatusSentTo", name, settings.RemoteDirectory));

        string reason = error.Trim().Split('\n').LastOrDefault()?.Trim() ?? $"scp exited {process.ExitCode}";
        return (false, Language.Format("L_StatusUploadFailed", name, reason));
    }
}
