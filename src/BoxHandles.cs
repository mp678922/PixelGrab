using System.Drawing;

namespace PixelGrab;

internal static class BoxHandles
{
    public static Point[] Around(Rectangle r)
    {
        int x = r.Left + r.Width / 2, y = r.Top + r.Height / 2;
        return [r.Location, new(x,r.Top), new(r.Right,r.Top), new(r.Right,y), new(r.Right,r.Bottom),
            new(x,r.Bottom), new(r.Left,r.Bottom), new(r.Left,y)];
    }
    public static int Near(Point[] handles, Point p, int distance)
    {
        int best = -1; long shortest = (long)distance * distance + 1;
        for (int i = 0; i < handles.Length; i++)
        {
            long dx = p.X - handles[i].X, dy = p.Y - handles[i].Y;
            if (dx * dx + dy * dy < shortest) { shortest = dx * dx + dy * dy; best = i; }
        }
        return best;
    }
    public static Rectangle Resize(Rectangle r, int handle, Point p)
    {
        int l = r.Left, t = r.Top, b = r.Bottom, right = r.Right;
        if (handle is 0 or 6 or 7) l = Math.Min(right - 1, p.X);
        if (handle is 2 or 3 or 4) right = Math.Max(l + 1, p.X);
        if (handle is 0 or 1 or 2) t = Math.Min(b - 1, p.Y);
        if (handle is 4 or 5 or 6) b = Math.Max(t + 1, p.Y);
        return Rectangle.FromLTRB(l, t, right, b);
    }
    public static Rectangle Shift(Rectangle r, Point delta, Size size)
    {
        int Limit(int change, int offset, int extent, int max) =>
            Compat.Clamp(change, Math.Min(0, -offset), Math.Max(0, max - offset - extent));
        r.Offset(Limit(delta.X, r.Left, r.Width, size.Width), Limit(delta.Y, r.Top, r.Height, size.Height));
        return r;
    }
}
