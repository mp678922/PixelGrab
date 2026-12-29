using System.Drawing;
using System.Windows.Forms;

namespace PixelGrab;

// WinForms overlays draw in physical pixels, using the same palette as WPF.
internal static class PixelOverlay
{
    public static Color Rgb(System.Windows.Media.SolidColorBrush brush)
    {
        var c = brush.Color;
        return Color.FromArgb(c.R, c.G, c.B);
    }
    public static Color Highlight => Rgb(UI.Skin.Primary);
    public static Color Line => Rgb(UI.Skin.Line);
    public static Color Header => Rgb(UI.Skin.Header);
    public static Color Title => Rgb(UI.Skin.Title);

    public static void Panel(Graphics g, Rectangle area)
    {
        using var edge = new SolidBrush(Line);
        using var plate = new SolidBrush(Header);
        g.FillRectangle(edge, area);
        g.FillRectangle(plate, area.X + 2, area.Y + 2, area.Width - 4, area.Height - 5);
    }

    public static Color Key(Graphics g, Rectangle slot, bool selected, bool confirm)
    {
        var skin = UI.Skin;
        using var edge = new SolidBrush(Line);
        using var face = new SolidBrush(Rgb(confirm ? skin.Primary : selected ? skin.Capture : skin.ButtonFace));
        g.FillRectangle(edge, slot.Left + 1, slot.Top + 3, slot.Width - 2, slot.Height - 6);
        g.FillRectangle(face, slot.Left + 2, slot.Top + 4, slot.Width - 4, slot.Height - 10);
        return Rgb(confirm ? skin.OnPrimary : selected ? skin.OnCapture : skin.Text);
    }
}

internal sealed class TrayRenderer : ToolStripProfessionalRenderer
{
    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) =>
        e.Graphics.Clear(PixelOverlay.Rgb(UI.Skin.ButtonFace));

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        using var pen = new Pen(PixelOverlay.Line, 2);
        e.Graphics.DrawRectangle(pen, 1, 1, e.ToolStrip.Width - 2, e.ToolStrip.Height - 2);
    }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        if (!e.Item.Selected) return;
        using var brush = new SolidBrush(PixelOverlay.Highlight);
        e.Graphics.FillRectangle(brush, 2, 0, e.Item.Width - 4, e.Item.Height);
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = PixelOverlay.Rgb(e.Item.Selected ? UI.Skin.OnPrimary : UI.Skin.Text);
        base.OnRenderItemText(e);
    }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        using var pen = new Pen(PixelOverlay.Rgb(UI.Skin.Muted));
        e.Graphics.DrawLine(pen, 6, e.Item.Height / 2, e.Item.Width - 6, e.Item.Height / 2);
    }
}
