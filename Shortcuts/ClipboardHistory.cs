using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;

namespace ZaparoBar.Shortcuts;

/// <summary>
/// The last few things that were copied, so a clipboard that has been overwritten is not lost.
/// Text only, in memory only: nothing here is ever written to disk, and closing the strip
/// forgets the lot.
/// </summary>
/// <remarks>
/// Windows delivers <c>WM_CLIPBOARDUPDATE</c> to a clipboard format listener, which is the
/// modern replacement for the viewer chain — no cooperation from other apps, and nothing to
/// repair when one of them exits without unhooking.
/// </remarks>
public sealed class ClipboardHistory : IDisposable
{
    private const int WmClipboardUpdate = 0x031D;
    private const int MaxItems = 30;
    private const int PreviewLength = 64;

    private readonly Window _window;
    private readonly List<string> _entries = [];

    private HwndSource? _source;
    private IntPtr _handle;
    private bool _listening;

    /// <summary>
    /// Set while an old entry is being put back, so the update it causes does not reshuffle
    /// the list under the person reading it.
    /// </summary>
    private bool _selfCopy;

    public ClipboardHistory(Window window) => _window = window;

    public IReadOnlyList<string> Entries => _entries;

    public void Start()
    {
        if (_listening) return;

        var helper = new WindowInteropHelper(_window);
        if (helper.Handle == IntPtr.Zero) helper.EnsureHandle();

        _handle = helper.Handle;
        _source = HwndSource.FromHwnd(_handle);
        _source?.AddHook(WindowProc);

        _listening = AddClipboardFormatListener(_handle);

        // Seed with whatever is on the clipboard right now, so the first pick is useful.
        Remember(Read());
    }

    public void Clear() => _entries.Clear();

    /// <summary>
    /// Puts an entry back on the clipboard. Deliberately does <em>not</em> reorder the list:
    /// it stays a record of what was copied, so a repeated pick is where it was last time.
    /// </summary>
    public bool Restore(string text)
    {
        try
        {
            _selfCopy = true;
            System.Windows.Clipboard.SetText(text);
            return true;
        }
        catch
        {
            // Another process can hold the clipboard open; that is a moment, not a fault.
            _selfCopy = false;
            return false;
        }
    }

    /// <summary>One entry flattened onto a single line, for a menu that has one line per entry.</summary>
    public static string Preview(string text)
    {
        var flat = new StringBuilder(text.Length);
        bool lastWasSpace = false;

        foreach (char c in text)
        {
            bool space = c is '\r' or '\n' or '\t' or ' ';
            if (space)
            {
                if (!lastWasSpace) flat.Append(' ');
                lastWasSpace = true;
            }
            else
            {
                flat.Append(c);
                lastWasSpace = false;
            }
        }

        string line = flat.ToString().Trim();
        if (line.Length > PreviewLength) line = string.Concat(line.AsSpan(0, PreviewLength - 1), "…");

        // Otherwise an underscore is eaten as a menu mnemonic and the text reads wrong.
        return line.Replace("_", "__");
    }

    private static string? Read()
    {
        try
        {
            return System.Windows.Clipboard.ContainsText() ? System.Windows.Clipboard.GetText() : null;
        }
        catch
        {
            return null;
        }
    }

    private void Remember(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;

        int existing = _entries.IndexOf(text);
        if (existing >= 0) _entries.RemoveAt(existing); // move to the top rather than duplicate

        _entries.Insert(0, text);
        while (_entries.Count > MaxItems) _entries.RemoveAt(_entries.Count - 1);
    }

    private IntPtr WindowProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != WmClipboardUpdate) return IntPtr.Zero;

        if (_selfCopy) _selfCopy = false;
        else Remember(Read());

        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_listening)
        {
            RemoveClipboardFormatListener(_handle);
            _listening = false;
        }

        _source?.RemoveHook(WindowProc);
        _source = null;
        _entries.Clear();
    }

    [DllImport("user32.dll")]
    private static extern bool AddClipboardFormatListener(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool RemoveClipboardFormatListener(IntPtr hWnd);
}
