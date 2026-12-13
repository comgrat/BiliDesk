using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace BiliDesk.Helpers;

public static class WindowBackdropHelper
{
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWA_SYSTEMBACKDROP_TYPE = 38;

    private const int DWMWCP_DONOTROUND = 1;
    private const int DWMWCP_ROUND = 2;
    private const int DWMSBT_NONE = 1;
    private const int DWMSBT_MAINWINDOW = 2; // Mica

    private const uint MONITOR_DEFAULTTONEAREST = 2;
    private const uint SWP_FRAMECHANGED = 0x0020;
    private const uint SWP_SHOWWINDOW = 0x0040;
    private static readonly IntPtr HWND_TOP = IntPtr.Zero;

    [StructLayout(LayoutKind.Sequential)]
    public struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
        public int Width => Right - Left;
        public int Height => Bottom - Top;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public NativeRect rcMonitor;
        public NativeRect rcWork;
        public int dwFlags;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(
        IntPtr hWnd,
        IntPtr hWndInsertAfter,
        int x,
        int y,
        int cx,
        int cy,
        uint uFlags);

    public static void ApplyWindowChromeEffects(Window window, bool isDark, bool enableMica = false, bool roundedCorners = true)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;

        try
        {
            int darkVal = isDark ? 1 : 0;
            _ = DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkVal, sizeof(int));

            int corner = roundedCorners ? DWMWCP_ROUND : DWMWCP_DONOTROUND;
            _ = DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));

            if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621))
            {
                int backdrop = enableMica ? DWMSBT_MAINWINDOW : DWMSBT_NONE;
                _ = DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref backdrop, sizeof(int));
            }
        }
        catch
        {
            // Safe fallback on older Windows builds.
        }
    }

    public static (NativeRect Physical, Rect Dip) GetCurrentMonitorBounds(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd != IntPtr.Zero)
        {
            var hMon = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
            if (hMon != IntPtr.Zero)
            {
                var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
                if (GetMonitorInfo(hMon, ref info))
                {
                    var rc = info.rcMonitor;
                    var source = PresentationSource.FromVisual(window);
                    if (source?.CompositionTarget is not null)
                    {
                        var m = source.CompositionTarget.TransformFromDevice;
                        var tl = m.Transform(new Point(rc.Left, rc.Top));
                        var br = m.Transform(new Point(rc.Right, rc.Bottom));
                        return (rc, new Rect(tl, br));
                    }
                    return (rc, new Rect(rc.Left, rc.Top, rc.Width, rc.Height));
                }
            }
        }

        var fallbackDip = new Rect(0, 0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);
        var fallbackPhys = new NativeRect
        {
            Left = 0,
            Top = 0,
            Right = (int)Math.Round(fallbackDip.Width),
            Bottom = (int)Math.Round(fallbackDip.Height)
        };
        return (fallbackPhys, fallbackDip);
    }

    public static void ApplyExactFullscreenBounds(Window window, NativeRect monitorRect)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero || monitorRect.Width <= 0 || monitorRect.Height <= 0) return;

        try
        {
            int corner = DWMWCP_DONOTROUND;
            _ = DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));
        }
        catch { }

        _ = SetWindowPos(
            hwnd,
            HWND_TOP,
            monitorRect.Left,
            monitorRect.Top,
            monitorRect.Width,
            monitorRect.Height,
            SWP_FRAMECHANGED | SWP_SHOWWINDOW);
    }
}
