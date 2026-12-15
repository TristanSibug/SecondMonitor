using System;
using System.Drawing;
using System.Runtime.InteropServices;

// The system owns the cursor. Only GetIconInfo's bitmap copies belong to us.
sealed class DesktopCursor
{
    [StructLayout(LayoutKind.Sequential)]
    struct CursorInfo { public int Size, Flags; public IntPtr Handle; public Point Position; }
    [StructLayout(LayoutKind.Sequential)]
    struct IconInfo { public int IsIcon, X, Y; public IntPtr Mask, Color; }

    [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CursorInfo info);
    [DllImport("user32.dll")] static extern bool GetIconInfo(IntPtr cursor,out IconInfo icon);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr bitmap);
    [DllImport("user32.dll")] static extern bool DrawIconEx(IntPtr dc,int x,int y,IntPtr cursor,
        int width,int height,int step,IntPtr brush,int flags);

    IntPtr last;
    Point hotspot;

    public void Draw(Graphics graphics, Rectangle monitor)
    {
        var cursor = new CursorInfo { Size = Marshal.SizeOf<CursorInfo>() };
        if (!GetCursorInfo(ref cursor) || cursor.Flags != 1 || cursor.Handle == IntPtr.Zero) return;
        if (cursor.Handle != last)
        {
            if (!GetIconInfo(cursor.Handle,out var icon)) return;
            hotspot = new Point(icon.X,icon.Y);
            last = cursor.Handle;
            if (icon.Mask != IntPtr.Zero) DeleteObject(icon.Mask);
            if (icon.Color != IntPtr.Zero) DeleteObject(icon.Color);
        }
        int x = cursor.Position.X-monitor.X-hotspot.X;
        int y = cursor.Position.Y-monitor.Y-hotspot.Y;
        if (x >= monitor.Width || y >= monitor.Height || x < -512 || y < -512) return;
        var dc = graphics.GetHdc();
        try { DrawIconEx(dc,x,y,cursor.Handle,0,0,0,IntPtr.Zero,3); }
        finally { graphics.ReleaseHdc(dc); }
    }
}
