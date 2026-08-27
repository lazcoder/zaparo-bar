using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;
using ZaparoBar.Settings;
using Strings = ZaparoBar.Localization.Language;

// System.Windows.Media has its own PixelFormat and Point; this file means the GDI+ ones.
using PixelFormat = System.Drawing.Imaging.PixelFormat;
using Point = System.Drawing.Point;
using Rectangle = System.Drawing.Rectangle;

namespace ZaparoBar.Shortcuts;

/// <summary>
/// Drag a region, get its text on the clipboard. The recogniser is Windows' own — the engine
/// behind the Snipping Tool's text actions — so there is nothing to install and nothing leaves
/// the machine.
/// </summary>
internal static class TextRecognizer
{
    /// <summary>Small on-screen text recognises badly at native size; two-to-one fixes most of it.</summary>
    private const int Upscale = 2;

    /// <summary>An upscaled full-desktop grab is a large bitmap on a slow machine. Cap it.</summary>
    private const int MaxEdge = 4000;

    private static OcrEngine? _engine;
    private static bool _loaded;

    /// <summary>The languages Windows can recognise, which is a subset of those installed.</summary>
    public static IReadOnlyList<Language> Available => OcrEngine.AvailableRecognizerLanguages.ToList();

    /// <summary>The tag in use, or empty if no recogniser could be created at all.</summary>
    public static string CurrentTag { get; private set; } = "";

    public static bool IsAvailable => Engine is not null;

    /// <summary>
    /// One engine for the whole session: building it is the slow part of a capture, and the
    /// language changes about once a year.
    /// </summary>
    private static OcrEngine? Engine
    {
        get
        {
            if (_loaded) return _engine;
            _loaded = true;

            Load(AppSettings.Current.OcrLanguage);
            return _engine;
        }
    }

    /// <summary>
    /// Picks the recogniser language and remembers it. This is the whole fix for mangled
    /// accented text: an English-only model has no ç, ş, ğ or dotless ı in its character set,
    /// so it silently maps them onto the nearest ASCII shape. No amount of preprocessing
    /// recovers a glyph the model cannot produce.
    /// </summary>
    public static void Use(string tag)
    {
        Load(tag);
        _loaded = true;

        AppSettings.Current.OcrLanguage = CurrentTag;
        AppSettings.Current.Save();
    }

    /// <summary>
    /// What to recognise with when nothing has been chosen. Turkish rather than whatever the
    /// user profile says, because its character set contains English's: Turkish text keeps its
    /// ç ş ğ ı, and English text reads exactly as it would under the English model. The reverse
    /// is not true, which is why the profile default was the wrong one to start from.
    /// </summary>
    private const string PreferredTag = "tr";

    private static void Load(string? wanted)
    {
        if (TryLoad(wanted)) return;
        if (TryLoad(PreferredTag)) return;

        _engine = OcrEngine.TryCreateFromUserProfileLanguages();
        CurrentTag = _engine?.RecognizerLanguage.LanguageTag ?? "";
    }

    /// <summary>
    /// Builds the engine for one tag, if that recogniser is installed. A tag may be written
    /// either way round — "tr" and "tr-TR" name the same recogniser — so a bare language
    /// matches a regional tag and the other way about.
    /// </summary>
    private static bool TryLoad(string? wanted)
    {
        if (string.IsNullOrEmpty(wanted)) return false;

        foreach (Language language in OcrEngine.AvailableRecognizerLanguages)
        {
            if (!Matches(language.LanguageTag, wanted)) continue;

            _engine = OcrEngine.TryCreateFromLanguage(language);
            if (_engine is null) continue;

            CurrentTag = language.LanguageTag;
            return true;
        }

        return false;
    }

    private static bool Matches(string tag, string wanted) =>
        string.Equals(tag, wanted, StringComparison.OrdinalIgnoreCase)
        || tag.StartsWith(wanted + "-", StringComparison.OrdinalIgnoreCase)
        || wanted.StartsWith(tag + "-", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The whole gesture: overlay, recognise, clipboard — each outcome reported as a line the
    /// status text can show. Nothing throws out of here.
    /// </summary>
    public static async Task RunAsync(Action<string> report)
    {
        OcrEngine? engine = Engine;
        if (engine is null)
        {
            report(Strings.Get("L_StatusOcrNone"));
            return;
        }

        Rectangle region;
        try
        {
            using var overlay = new RegionOverlay();
            if (overlay.ShowDialog() != DialogResult.OK) return;
            region = overlay.Selection;
        }
        catch (Exception ex)
        {
            report($"Selection failed: {ex.Message}");
            return;
        }

        if (region.Width < 4 || region.Height < 4) return;

        string text;
        try
        {
            using Bitmap shot = Grab(region);
            using Bitmap prepared = Prepare(shot);
            text = await RecognizeAsync(engine, prepared);
        }
        catch (Exception ex)
        {
            report($"Text capture failed: {ex.Message}");
            return;
        }

        text = text.Trim();
        if (text.Length == 0)
        {
            report(Strings.Get("L_StatusOcrNoText"));
            return;
        }

        try
        {
            System.Windows.Clipboard.SetText(text);
        }
        catch (Exception ex)
        {
            report($"Text read, but the clipboard refused it: {ex.Message}");
            return;
        }

        int lines = text.Split('\n').Length;
        report(Strings.Format("L_StatusOcrCopied", text.Length, lines, CurrentTag));
    }

    private static Bitmap Grab(Rectangle region)
    {
        var bitmap = new Bitmap(region.Width, region.Height, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bitmap))
            g.CopyFromScreen(region.Location, Point.Empty, region.Size, CopyPixelOperation.SourceCopy);

        return bitmap;
    }

    /// <summary>
    /// Upscale and flatten to grey in one pass. The grey is luminance-weighted rather than a
    /// plain average, so coloured text on a coloured background still collapses to real
    /// contrast instead of two similar mid-greys.
    /// </summary>
    private static Bitmap Prepare(Bitmap source)
    {
        int scale = Math.Max(source.Width, source.Height) * Upscale > MaxEdge ? 1 : Upscale;
        int width = source.Width * scale;
        int height = source.Height * scale;

        var prepared = new Bitmap(width, height, PixelFormat.Format32bppArgb);

        // The bottom row forces alpha to 1 whatever the source had. CopyFromScreen is not
        // required to produce a sane alpha channel, and the recogniser is handed premultiplied
        // pixels — where a zero alpha means a transparent, that is blank, image.
        var matrix = new ColorMatrix([
            [0.30f, 0.30f, 0.30f, 0, 0],
            [0.59f, 0.59f, 0.59f, 0, 0],
            [0.11f, 0.11f, 0.11f, 0, 0],
            [0, 0, 0, 0, 0],
            [0, 0, 0, 1, 1]
        ]);

        using (Graphics g = Graphics.FromImage(prepared))
        using (var attributes = new ImageAttributes())
        {
            attributes.SetColorMatrix(matrix);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.DrawImage(source, new Rectangle(0, 0, width, height),
                0, 0, source.Width, source.Height, GraphicsUnit.Pixel, attributes);
        }

        return prepared;
    }

    /// <summary>
    /// GDI+ bitmap to WinRT bitmap by copying pixels, rather than by encoding a PNG and
    /// decoding it again. Both sides are 32-bit blue-green-red-alpha in memory, so the copy is
    /// the whole conversion — and on this machine that is the difference between a capture
    /// that feels instant and one that does not.
    /// </summary>
    private static async Task<string> RecognizeAsync(OcrEngine engine, Bitmap bitmap)
    {
        var writer = new DataWriter();
        writer.WriteBytes(ReadPixels(bitmap));
        IBuffer buffer = writer.DetachBuffer();

        using SoftwareBitmap software = SoftwareBitmap.CreateCopyFromBuffer(
            buffer, BitmapPixelFormat.Bgra8, bitmap.Width, bitmap.Height, BitmapAlphaMode.Premultiplied);

        OcrResult result = await engine.RecognizeAsync(software);

        // OcrResult.Text glues every line into one; the per-line form is what was on screen.
        return string.Join("\r\n", result.Lines.Select(line => line.Text));
    }

    /// <summary>
    /// Rows are copied one at a time because a locked bitmap pads each row out to a multiple of
    /// four bytes and the WinRT buffer expects none of that padding.
    /// </summary>
    private static byte[] ReadPixels(Bitmap bitmap)
    {
        var area = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
        BitmapData data = bitmap.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);

        try
        {
            int rowBytes = bitmap.Width * 4;
            var pixels = new byte[rowBytes * bitmap.Height];

            for (int y = 0; y < bitmap.Height; y++)
                Marshal.Copy(data.Scan0 + y * data.Stride, pixels, y * rowBytes, rowBytes);

            return pixels;
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }
}
