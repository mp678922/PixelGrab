using System.Drawing;
using System.Windows.Forms;

namespace PixelGrab;

// Draw over the frozen selection. No clipboard or disk write occurs until confirmation.
internal sealed class InkLayer : IDisposable
{
    readonly List<(Tool tool, List<Point> points)> strokes = [];
    readonly List<Point> stroke = [];
    readonly string[] tools = [L.T("箭頭"), L.T("矩形"), L.T("畫筆"), L.T("遮蔽"), L.T("復原"), L.T("編輯"), L.T("完成")];
    readonly D.Drawing2D.GraphicsPath[] icons;
    readonly Tool[] types = [Tool.Arrow, Tool.Box, Tool.Pen, Tool.Mask];
    readonly Rectangle box, palette;
    readonly Bitmap clean;
    readonly Bitmap marked;
    Bitmap? preview;
    int active;
    public bool Drawing => stroke.Count > 0;
    public bool HasWork => strokes.Count > 0 || Drawing;
    public void CancelStroke() { stroke.Clear(); preview?.Dispose(); preview = null; }
    public InkLayer(Bitmap frozen, Rectangle rect, Rectangle work)
    {
        box = rect;
        icons = tools.Select(EditorIcons.Shape).ToArray();
        clean = frozen.Clone(rect, D.Imaging.PixelFormat.Format32bppArgb);
        marked = new Bitmap(clean);
        using var font = new Font("Microsoft JhengHei UI",11,FontStyle.Bold);
        int cell = Math.Max(62, tools.Max(t=>TextRenderer.MeasureText(t,font,Size.Empty,TextFormatFlags.NoPadding).Width)+29);
        int width = Math.Min(work.Width, tools.Length * cell);
        int x = Compat.Clamp(box.Right - width, work.Left, work.Right - width);
        int y = box.Bottom + 48 <= work.Bottom ? box.Bottom + 7 : box.Top - 48 >= work.Top ? box.Top - 47 : work.Top + 6;
        palette = new Rectangle(x, y, width, 40);
    }
    public EditorDocument.Mark[] Marks => strokes.Select(s => new EditorDocument.Mark(s.tool,
        s.tool == Tool.Pen ? s.points.ToArray() : [s.points[0],s.points[s.points.Count - 1]],
        s.tool == Tool.Mask ? Color.Black : Color.FromArgb(239,60,57), 4)).ToArray();
    internal Rectangle Toolbar => palette;
    public Bitmap Extract() => new(marked);
    void Draw(Bitmap target, Tool t, List<Point> pts) => Images.Draw(target, clean, t, pts, t == Tool.Mask ? Color.Black : Color.FromArgb(239, 60, 57), 4, "", 1);
    Point Local(Point p) => new(Compat.Clamp(p.X - box.X, 0, box.Width), Compat.Clamp(p.Y - box.Y, 0, box.Height));
    public int Down(Point p)
    {
        if (palette.Contains(p))
        {
            int n = (p.X - palette.Left) * tools.Length / palette.Width;
            if (n < 4) active = n;
            else if (n == 4 && strokes.Count > 0)
            {
                strokes.RemoveAt(strokes.Count - 1);
                using (var g = Graphics.FromImage(marked)) g.DrawImageUnscaled(clean, 0, 0);
                foreach (var item in strokes) Draw(marked, item.tool, item.points);
            }
            return n;
        }
        if (box.Contains(p)) { stroke.Clear(); stroke.Add(Local(p)); }
        return -1;
    }
    public void Move(Point p, bool done)
    {
        if (!Drawing) return;
        var point = Local(p);
        if (point != stroke[stroke.Count - 1]) stroke.Add(point);
        preview?.Dispose(); preview = null;
        if (done)
        {
            if (stroke.Count > 1 || active == 2)
            {
                Draw(marked, types[active], stroke); strokes.Add((types[active], new List<Point>(stroke)));
            }
            stroke.Clear();
        }
        else if (stroke.Count > 1 && types[active] != Tool.Mask)
        {
            preview = new Bitmap(marked); Draw(preview, types[active], stroke);
        }
    }
    public void Paint(Graphics g, Font label)
    {
        g.DrawImageUnscaled(preview ?? marked, box.Location);
        if (stroke.Count > 1 && types[active] is Tool.Mask or Tool.Box)
        {
            var region = Selection.Between(stroke[0], stroke[stroke.Count - 1]);
            region.Offset(box.Location);
            using var shadow = new Pen(Color.FromArgb(175, 0, 24, 36), 3);
            using var dash = new Pen(PixelOverlay.Highlight, 1.5f) { DashStyle = D.Drawing2D.DashStyle.Dash };
            using var tint = new SolidBrush(Color.FromArgb(40, PixelOverlay.Highlight));
            if (types[active] == Tool.Mask) g.FillRectangle(tint, region);
            g.DrawRectangle(shadow, region); g.DrawRectangle(dash, region);
        }
        PixelOverlay.Panel(g, palette);
        for (int i = 0; i < tools.Length; i++)
        {
            var slot = new Rectangle(palette.X + i * palette.Width / tools.Length, palette.Y, palette.Width / tools.Length, 40);
            var ink = PixelOverlay.Key(g, slot, i == active, i == 6);
            if (i == 4 && strokes.Count == 0) ink = PixelOverlay.Rgb(UI.Skin.Muted);
            if (slot.Width >= 55 && slot.Width >= TextRenderer.MeasureText(tools[i],label,Size.Empty,TextFormatFlags.NoPadding).Width+24)
            {
                var saved = g.Save();
                g.SmoothingMode = D.Drawing2D.SmoothingMode.AntiAlias;
                g.TranslateTransform(slot.Left + 5, slot.Top + 11);
                g.ScaleTransform(.75f, .75f);
                using var pen = new Pen(ink, 2.1f) { LineJoin = D.Drawing2D.LineJoin.Round, StartCap = D.Drawing2D.LineCap.Round, EndCap = D.Drawing2D.LineCap.Round };
                g.DrawPath(pen, icons[i]);
                g.Restore(saved);
                slot.X += 21; slot.Width -= 21;
            }
            TextRenderer.DrawText(g, tools[i], label, slot, ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }
    public void Dispose() { foreach (var icon in icons) icon.Dispose(); clean.Dispose(); marked.Dispose(); preview?.Dispose(); }
}
