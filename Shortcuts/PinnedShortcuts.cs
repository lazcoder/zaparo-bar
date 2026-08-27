using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ZaparoBar.Settings;

namespace ZaparoBar.Shortcuts;

/// <summary>
/// The things dropped onto the strip: programs, scripts, folders, documents — whatever Explorer
/// would open. Each is stored as a path and shown as the icon Windows already has for it, so the
/// strip never has to know what any of them are.
/// </summary>
internal static class PinnedShortcuts
{
    /// <summary>
    /// Adds every dropped path that is not already pinned, keeping the order they arrived in.
    /// Returns how many were new, which is all the status line needs to say.
    /// </summary>
    public static int Add(IEnumerable<string> paths)
    {
        AppSettings settings = AppSettings.Current;
        int added = 0;

        foreach (string path in paths)
        {
            if (!File.Exists(path) && !Directory.Exists(path)) continue;
            if (settings.Shortcuts.Any(s => string.Equals(s.Path, path, StringComparison.OrdinalIgnoreCase)))
                continue;

            settings.Shortcuts.Add(new PinnedShortcut { Path = path, Label = DefaultLabel(path) });
            added++;
        }

        if (added > 0) settings.Save();
        return added;
    }

    /// <summary>
    /// Moves one pinned item to where another one sits. Dropping a button onto its neighbour is
    /// the whole gesture: no insertion points to aim at, and every drop lands somewhere sensible.
    /// </summary>
    public static void Move(string path, string ontoPath)
    {
        AppSettings settings = AppSettings.Current;

        int from = IndexOf(settings, path);
        int to = IndexOf(settings, ontoPath);
        if (from < 0 || to < 0 || from == to) return;

        PinnedShortcut moved = settings.Shortcuts[from];
        settings.Shortcuts.RemoveAt(from);
        settings.Shortcuts.Insert(to, moved);
        settings.Save();
    }

    public static bool Contains(string path) => IndexOf(AppSettings.Current, path) >= 0;

    private static int IndexOf(AppSettings settings, string path) =>
        settings.Shortcuts.FindIndex(
            s => string.Equals(s.Path, path, StringComparison.OrdinalIgnoreCase));

    public static void Remove(string path)
    {
        AppSettings settings = AppSettings.Current;
        int removed = settings.Shortcuts.RemoveAll(
            s => string.Equals(s.Path, path, StringComparison.OrdinalIgnoreCase));

        if (removed > 0) settings.Save();
    }

    /// <summary>A shortcut's own name, minus the extension nobody needs to read on a taskbar.</summary>
    public static string DefaultLabel(string path)
    {
        string name = Path.GetFileNameWithoutExtension(path);

        // A drive root has no file name at all, and a trailing separator is not a label.
        return name.Length > 0 ? name : path.TrimEnd(Path.DirectorySeparatorChar);
    }

    /// <summary>
    /// The icon Explorer shows for this path, at the small size the strip draws. Anything that
    /// cannot be read - a network path that is away, a file deleted since it was pinned - comes
    /// back null, and the caller falls back to text.
    /// </summary>
    public static ImageSource? Icon(string path)
    {
        var info = new ShellFileInfo();
        IntPtr result = SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf(info),
            ShellFileInfoIcon | ShellFileInfoSmallIcon | ShellFileInfoUseFileAttributes);

        if (result == IntPtr.Zero || info.Icon == IntPtr.Zero) return null;

        try
        {
            ImageSource icon = Imaging.CreateBitmapSourceFromHIcon(
                info.Icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());

            icon.Freeze();
            return icon;
        }
        catch (Exception)
        {
            return null;
        }
        finally
        {
            // The handle is ours once SHGetFileInfo returns it, and a strip that leaks one per
            // repaint runs a desktop out of icon handles.
            DestroyIcon(info.Icon);
        }
    }

    private const uint ShellFileInfoIcon = 0x000000100;
    private const uint ShellFileInfoSmallIcon = 0x000000001;
    private const uint ShellFileInfoUseFileAttributes = 0x000000010;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShellFileInfo
    {
        public IntPtr Icon;
        public int IconIndex;
        public uint Attributes;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string DisplayName;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string TypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(
        string path, uint fileAttributes, ref ShellFileInfo info, uint size, uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr icon);
}
