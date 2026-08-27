using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace ZaparoBar.Native;

/// <summary>
/// System-wide hotkeys, hung off a window that already exists rather than a hidden one of
/// their own. The strip is always up, so it is the natural owner: no extra HWND, and the
/// registrations die with it.
/// </summary>
/// <remarks>
/// A hotkey belongs to whoever asked first, and the loser is told so only by the return value
/// of <c>RegisterHotKey</c>. So a failure is reported rather than swallowed — otherwise the key
/// silently does nothing and the app looks broken instead of the key looking taken.
/// </remarks>
public sealed class GlobalHotkeys : IDisposable
{
    private const int WmHotkey = 0x0312;

    /// <summary>Held down long enough, a hotkey otherwise repeats like a held letter key.</summary>
    private const uint ModNoRepeat = 0x4000;

    private readonly Window _window;
    private readonly Dictionary<int, Action> _actions = [];

    private HwndSource? _source;
    private IntPtr _handle;
    private int _nextId = 0x5400;

    public GlobalHotkeys(Window window) => _window = window;

    /// <summary>The keys that were already taken, in the form a person would type them.</summary>
    public List<string> Rejected { get; } = [];

    /// <summary>
    /// Claims one combination. Safe to call before the window is shown: the handle is forced
    /// into existence, which is what <see cref="Dock"/>-style native work needs anyway.
    /// </summary>
    public void Register(Hotkey hotkey, Action action) => Register(hotkey.Modifiers, hotkey.Key, action);

    /// <summary>
    /// Drops every claim, so the set can be registered again from changed settings. The window
    /// and its hook stay: only the keys are given back.
    /// </summary>
    public void UnregisterAll()
    {
        foreach (int id in _actions.Keys) UnregisterHotKey(_handle, id);
        _actions.Clear();
        Rejected.Clear();
    }

    public void Register(ModifierKeys modifiers, Key key, Action action)
    {
        EnsureHook();

        int id = _nextId++;
        uint mods = (uint)modifiers | ModNoRepeat;

        if (RegisterHotKey(_handle, id, mods, (uint)KeyInterop.VirtualKeyFromKey(key)))
        {
            _actions[id] = action;
            return;
        }

        Rejected.Add(Describe(modifiers, key));
    }

    private static string Describe(ModifierKeys modifiers, Key key)
    {
        var parts = new List<string>();
        if (modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        parts.Add(key.ToString());
        return string.Join("+", parts);
    }

    private void EnsureHook()
    {
        if (_source is not null) return;

        var helper = new WindowInteropHelper(_window);
        if (helper.Handle == IntPtr.Zero) helper.EnsureHandle();

        _handle = helper.Handle;
        _source = HwndSource.FromHwnd(_handle);
        _source?.AddHook(WindowProc);
    }

    private IntPtr WindowProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey && _actions.TryGetValue(wParam.ToInt32(), out Action? action))
        {
            handled = true;
            action();
        }

        return IntPtr.Zero;
    }

    public void Dispose()
    {
        foreach (int id in _actions.Keys) UnregisterHotKey(_handle, id);
        _actions.Clear();

        _source?.RemoveHook(WindowProc);
        _source = null;
    }

    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint virtualKey);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
