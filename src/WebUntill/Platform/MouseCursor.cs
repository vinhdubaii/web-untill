using System.Runtime.InteropServices;
using Windows.Foundation;

namespace WebUntill;

/// <summary>Asks Windows where the mouse is, which works even when XAML gets no pointer events.</summary>
public static class MouseCursor
{
    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out NativePoint point);

    [DllImport("user32.dll")]
    private static extern bool ScreenToClient(IntPtr window, ref NativePoint point);

    /// <summary>The mouse in the window's XAML coordinates, or null when Windows will not say.</summary>
    public static Point? PositionIn(IntPtr window, double scale)
    {
        if (!GetCursorPos(out var point) || !ScreenToClient(window, ref point)) return null;
        return new Point(point.X / scale, point.Y / scale);
    }
}
