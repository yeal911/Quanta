using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Quanta.Presentation.Helpers;

internal static class WindowPlacement
{
    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr handle, IntPtr after, int x, int y, int w, int h, uint flags);

    internal static (int X, int Y) Position(System.Drawing.Rectangle area, int width, int height, bool overlay)
    {
        int dx = overlay ? area.Width - width - 36 : (area.Width - width) / 2;
        int dy = overlay ? (area.Height - height) / 2 : Math.Min(area.Height / 4, area.Height - height);
        return (area.Left + Math.Max(0, dx), area.Top + Math.Max(0, dy));
    }

    public static void Place(Window window, IntPtr reference, bool overlay = false)
    {
        var screen = System.Windows.Forms.Screen.FromHandle(reference);
        var area = screen.WorkingArea;
        var hwnd = new WindowInteropHelper(window).EnsureHandle();
        // Win32 coordinates are physical pixels. Recompute after WM_DPICHANGED.
        for (int pass = 0; pass < 2; pass++)
        {
            var dpi = VisualTreeHelper.GetDpi(window);
            var (x, y) = Position(area, (int)Math.Ceiling(window.Width * dpi.DpiScaleX),
                (int)Math.Ceiling((overlay ? window.Height : window.MaxHeight) * dpi.DpiScaleY), overlay);
            SetWindowPos(hwnd, IntPtr.Zero, x, y, 0, 0, 0x0015); // no size, z-order or activation change
        }
    }
}
