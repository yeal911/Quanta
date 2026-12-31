using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;
using System.Windows.Forms;

namespace Quanta.Services;

/// <summary>只读取指针附近的 11×11 个物理像素，放大预览和选中的颜色来自同一帧。</summary>
internal sealed class ScreenColorSampler
{
    private const int Radius = 5;
    private const int Side = Radius * 2 + 1;
    private static readonly IntPtr PerMonitorV2 = new(-4);

    public WriteableBitmap Preview { get; } = new(Side, Side, 96, 96, System.Windows.Media.PixelFormats.Bgr32, null);

    public Color Sample(IntPtr window)
    {
        // 不改变 Quanta 其他窗口的 DPI 模式。指针、显示器边界和 GDI 均使用物理坐标。
        var previous = SetThreadDpiAwarenessContext(PerMonitorV2);
        if (previous == IntPtr.Zero) throw new Win32Exception();
        try
        {
            var point = Cursor.Position;
            var screen = Screen.FromPoint(point).Bounds;
            var area = new Rectangle(point.X - Radius, point.Y - Radius, Side, Side);
            MovePreview(window, point, screen, area);
            return ReadPixels(area, screen);
        }
        finally
        {
            SetThreadDpiAwarenessContext(previous);
        }
    }

    private Color ReadPixels(Rectangle area, Rectangle screen)
    {
        var visible = Rectangle.Intersect(area, screen);
        if (visible.IsEmpty) throw new InvalidOperationException("Cursor outside display");

        Preview.Lock();
        try
        {
            using var pixels = new Bitmap(Side, Side, Preview.BackBufferStride, PixelFormat.Format32bppRgb, Preview.BackBuffer);
            using (var graphics = Graphics.FromImage(pixels))
            {
                // 边缘裁剪只移动拷贝的目标位置，确保十字中心仍然对应指针。
                if (visible != area) graphics.Clear(Color.Black);
                graphics.CopyFromScreen(visible.Left, visible.Top,
                    visible.Left - area.Left, visible.Top - area.Top, visible.Size);
            }
            Preview.AddDirtyRect(new System.Windows.Int32Rect(0, 0, Side, Side));
            return pixels.GetPixel(Radius, Radius);
        }
        finally
        {
            Preview.Unlock();
        }
    }

    private static void MovePreview(IntPtr window, Point point, Rectangle screen, Rectangle area)
    {
        if (!GetWindowRect(window, out var rect)) throw new Win32Exception();
        var old = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
        var position = PreviewPosition(point, screen, old.Size);
        if (old.Location == position) return;

        const uint NoSizeNoZOrderNoActivate = 0x0001 | 0x0004 | 0x0010;
        if (!SetWindowPos(window, IntPtr.Zero, position.X, position.Y, 0, 0, NoSizeNoZOrderNoActivate))
            throw new Win32Exception();

        // 快速移入上一帧的浮窗时，等合成器移走浮窗再取样。
        if (old.IntersectsWith(area)) DwmFlush();
    }

    internal static Point PreviewPosition(Point point, Rectangle screen, Size size)
    {
        const int gap = 22;
        int x = point.X + gap + size.Width <= screen.Right ? point.X + gap : point.X - gap - size.Width;
        int y = point.Y + gap + size.Height <= screen.Bottom ? point.Y + gap : point.Y - gap - size.Height;
        return new Point(Math.Max(screen.Left, x), Math.Max(screen.Top, y));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetWindowRect(IntPtr window, out Rect rect);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

    [DllImport("dwmapi.dll")]
    private static extern int DwmFlush();
}
