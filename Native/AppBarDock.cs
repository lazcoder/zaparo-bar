using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace ZaparoBar.Native;

public enum AppBarEdge
{
    Top = 1,
    Bottom = 3
}

/// <summary>
/// Docks a window to a screen edge as a Windows application desktop toolbar.
/// The shell then reserves that strip: maximised windows stop short of it and
/// nothing covers it. This is the supported replacement for a taskbar toolbar,
/// which Windows 10 deprecated and Windows 11 removed altogether.
/// </summary>
public sealed class AppBarDock
{
    private const int AbmNew = 0x00000000;
    private const int AbmRemove = 0x00000001;
    private const int AbmQueryPos = 0x00000002;
    private const int AbmSetPos = 0x00000003;

    private const int AbnPosChanged = 0x00000001;
    private const int AbnFullScreenApp = 0x00000002;

    private const int SmCxScreen = 0;
    private const int SmCyScreen = 1;

    private readonly Window _window;

    private int _callbackMessage;
    private HwndSource? _source;
    private bool _docked;
    private AppBarEdge _edge;
    private double _thicknessDip;

    public AppBarDock(Window window) => _window = window;

    public bool IsDocked => _docked;

    public void Dock(AppBarEdge edge, double thicknessDip)
    {
        _edge = edge;
        _thicknessDip = thicknessDip;

        var helper = new WindowInteropHelper(_window);
        if (helper.Handle == IntPtr.Zero) helper.EnsureHandle();

        if (!_docked)
        {
            _source = HwndSource.FromHwnd(helper.Handle);
            _source?.AddHook(WindowProc);

            _callbackMessage = (int)RegisterWindowMessage("ZaparoBarAppBarMessage");

            var data = new AppBarData
            {
                cbSize = Marshal.SizeOf<AppBarData>(),
                hWnd = helper.Handle,
                uCallbackMessage = (uint)_callbackMessage
            };

            SHAppBarMessage(AbmNew, ref data);
            _docked = true;
        }

        Reposition();
    }

    public void Undock()
    {
        if (!_docked) return;

        var data = new AppBarData
        {
            cbSize = Marshal.SizeOf<AppBarData>(),
            hWnd = new WindowInteropHelper(_window).Handle
        };

        SHAppBarMessage(AbmRemove, ref data);
        _source?.RemoveHook(WindowProc);
        _source = null;
        _docked = false;
    }

    private void Reposition()
    {
        if (!_docked) return;

        int screenWidth = GetSystemMetrics(SmCxScreen);
        int screenHeight = GetSystemMetrics(SmCyScreen);
        int thickness = (int)Math.Round(ToDevicePixelsY(_thicknessDip));

        var data = new AppBarData
        {
            cbSize = Marshal.SizeOf<AppBarData>(),
            hWnd = new WindowInteropHelper(_window).Handle,
            uEdge = (uint)_edge,
            rc = new Rect
            {
                Left = 0,
                Right = screenWidth,
                Top = _edge == AppBarEdge.Top ? 0 : screenHeight - thickness,
                Bottom = _edge == AppBarEdge.Top ? thickness : screenHeight
            }
        };

        // The shell answers with the space it is willing to give — respect it,
        // otherwise this bar and the taskbar fight over the same pixels.
        SHAppBarMessage(AbmQueryPos, ref data);

        if (_edge == AppBarEdge.Top)
        {
            data.rc.Bottom = data.rc.Top + thickness;
        }
        else
        {
            data.rc.Top = data.rc.Bottom - thickness;
        }

        SHAppBarMessage(AbmSetPos, ref data);
        ApplyRect(data.rc);
    }

    private void ApplyRect(Rect rc)
    {
        Matrix fromDevice = PresentationSource.FromVisual(_window) is { } source
            ? source.CompositionTarget.TransformFromDevice
            : Matrix.Identity;

        Point topLeft = fromDevice.Transform(new Point(rc.Left, rc.Top));
        Point bottomRight = fromDevice.Transform(new Point(rc.Right, rc.Bottom));

        _window.Left = topLeft.X;
        _window.Top = topLeft.Y;
        _window.Width = bottomRight.X - topLeft.X;
        _window.Height = bottomRight.Y - topLeft.Y;
    }

    private double ToDevicePixelsY(double dip)
    {
        Matrix toDevice = PresentationSource.FromVisual(_window) is { } source
            ? source.CompositionTarget.TransformToDevice
            : Matrix.Identity;

        return dip * toDevice.M22;
    }

    private IntPtr WindowProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == _callbackMessage && (wParam.ToInt32() is AbnPosChanged or AbnFullScreenApp))
        {
            Reposition();
            handled = true;
        }

        return IntPtr.Zero;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AppBarData
    {
        public int cbSize;
        public IntPtr hWnd;
        public uint uCallbackMessage;
        public uint uEdge;
        public Rect rc;
        public IntPtr lParam;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint SHAppBarMessage(int message, ref AppBarData data);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessage(string message);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);
}
