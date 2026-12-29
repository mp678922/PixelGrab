using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PixelGrab;

internal sealed partial class Selection
{
    readonly bool precise, magnify;
    readonly string confirmText;
    bool adjusting, adjustingDrag;
    Rectangle original, bar;
    int handle;
    readonly List<int> bound = [];
    static readonly uint[] adjustKeys = [37,38,39,40,13];
    internal Rectangle Area => box;
    Rectangle MonitorBounds()
    {
        var bounds = Screen.FromPoint(new Point(mouse.X + desktop.Left, mouse.Y + desktop.Top)).Bounds;
        bounds.Offset(-desktop.Left, -desktop.Top);
        bounds.Intersect(ClientRectangle);
        return bounds.IsEmpty ? ClientRectangle : bounds;
    }
    void BeginAdjust()
    {
        adjusting = true; BindAdjust(); PlaceBar();
    }
    void BindAdjust()
    {
        for (int i=0; i<adjustKeys.Length; i++)
            if (Desktop.RegisterHotKey(Handle,91+i,i==4 ? 0x4000u : 0u,adjustKeys[i])) bound.Add(91+i);
    }
    void StopAdjust()
    {
        adjusting = adjustingDrag = false;
        foreach (int id in bound) Desktop.UnregisterHotKey(Handle,id);
        bound.Clear(); Cursor = Cursors.Cross;
    }
    void PlaceBar()
    {
        var limits = MonitorBounds();
        int needed = Math.Max(TextRenderer.MeasureText(confirmText,label).Width,TextRenderer.MeasureText(L.T("標註"),label).Width);
        int w = Math.Min(Math.Max(302,3*(needed+14)),limits.Width);
        int x = Compat.Clamp(box.Right-w,limits.Left,limits.Right-w);
        int y = box.Bottom+56 <= limits.Bottom ? box.Bottom+12 : box.Top-56 >= limits.Top ? box.Top-54 : limits.Bottom-48;
        bar = new Rectangle(x,Math.Max(limits.Top,y),w,40);
        Invalidate();
    }
    void FinishRegion()
    {
        result.TrySetResult(box); Close();
    }
    void StartInk()
    {
        StopAdjust();
        ink = new InkLayer(frozen, box, MonitorBounds());
        Invalidate();
    }
    void AdjustKey(int id)
    {
        if(mode==Mode.Color)
        {
            if(id==95) FinishRegion();
            else MoveTo(new Point(mouse.X+(id==91?-1:id==93?1:0),mouse.Y+(id==92?-1:id==94?1:0)));
            return;
        }
        if (!adjusting || adjustingDrag) return;
        if (id == 95) { FinishRegion(); return; }
        var delta = id switch { 91 => new Point(-1,0), 92 => new Point(0,-1), 93 => new Point(1,0), 94 => new Point(0,1), _ => Point.Empty };
        box = BoxHandles.Shift(box,delta,desktop.Size);
        PlaceBar();
    }
    void AdjustDown(Point point)
    {
        if (bar.Contains(point))
        {
            int index = (point.X - bar.Left) * 3 / bar.Width;
            if (index == 0) { StopAdjust(); box = Rectangle.Empty; Invalidate(); }
            else if (index == 1 && mode==Mode.Gif) EditBounds();
            else if (index == 1) StartInk();
            else FinishRegion();
            return;
        }
        handle = BoxHandles.Near(BoxHandles.Around(box),point,11);
        if (handle < 0 && !box.Contains(point)) return;
        start = point; original = box; adjustingDrag = true; Capture = true;
    }
    void EditBounds()
    {
        StopAdjust();
        if(escapeBound) { Desktop.UnregisterHotKey(Handle,88); escapeBound=false; }
        cancel.Stop();
        try
        {
            var dialog=new System.Windows.Window { Topmost=true };
            UI.Surface(dialog,L.T("錄製範圍"),355,212);
            var form=new System.Windows.Controls.StackPanel { Margin=new System.Windows.Thickness(18,10,18,10) };
            var row=new System.Windows.Controls.StackPanel { Orientation=System.Windows.Controls.Orientation.Horizontal };
            var w=new System.Windows.Controls.TextBox { Width=108,Text=box.Width.ToString() };
            var h=new System.Windows.Controls.TextBox { Width=108,Text=box.Height.ToString() };
            var ratio=new System.Windows.Controls.CheckBox { Content=L.T("鎖定比例"), IsChecked=true };
            w.TextChanged+=(_,_)=> { if(w.IsKeyboardFocused && ratio.IsChecked==true && int.TryParse(w.Text,out int n)) h.Text=Math.Round((double)n*box.Height/box.Width).ToString(); };
            h.TextChanged+=(_,_)=> { if(h.IsKeyboardFocused && ratio.IsChecked==true && int.TryParse(h.Text,out int n)) w.Text=Math.Round((double)n*box.Width/box.Height).ToString(); };
            row.Children.Add(w); row.Children.Add(UI.Text("   ×   ")); row.Children.Add(h);
            form.Children.Add(row); form.Children.Add(ratio);
            form.Children.Add(UI.Btn(L.T("套用尺寸"),()=>
            {
                if(!int.TryParse(w.Text,out var width) || !int.TryParse(h.Text,out var height) ||
                    width<8 || height<8 || width>desktop.Width || height>desktop.Height) throw new ArgumentException(L.T("請輸入桌面範圍內的有效尺寸。"));
                box=new Rectangle(Math.Min(box.X,desktop.Width-width),Math.Min(box.Y,desktop.Height-height),width,height);
                dialog.Close();
            },true));
            dialog.Content=form; dialog.ShowDialog();
        }
        finally { escapeBound=Desktop.RegisterHotKey(Handle,88,0x4000,27); escHeld=true; cancel.Start(); BeginAdjust(); }
    }
    void AdjustMove(Point p)
    {
        mouse = new Point(Compat.Clamp(p.X,0,desktop.Width-1),Compat.Clamp(p.Y,0,desktop.Height-1));
        if (adjustingDrag)
        {
            var edge = new Point(Compat.Clamp(p.X,0,desktop.Width), Compat.Clamp(p.Y,0,desktop.Height));
            box = handle < 0 ? BoxHandles.Shift(original,new Point(p.X-start.X,p.Y-start.Y),desktop.Size)
                : BoxHandles.Resize(original,handle,edge);
            Invalidate(); return;
        }
        Cursor = bar.Contains(p) ? Cursors.Hand : BoxHandles.Near(BoxHandles.Around(box),p,11) switch
        {
            0 or 4 => Cursors.SizeNWSE, 1 or 5 => Cursors.SizeNS, 2 or 6 => Cursors.SizeNESW,
            3 or 7 => Cursors.SizeWE, _ => box.Contains(p) ? Cursors.SizeAll : Cursors.Default
        };
    }
    void PaintAdjust(Graphics g)
    {
        using var edge = new SolidBrush(PixelOverlay.Line);
        using var active = new SolidBrush(PixelOverlay.Highlight);
        foreach (var point in BoxHandles.Around(box))
        {
            g.FillRectangle(edge,point.X-5,point.Y-5,10,10);
            g.FillRectangle(active,point.X-3,point.Y-3,6,6);
        }
        if (adjustingDrag) return;
        PixelOverlay.Panel(g,bar);
        string[] labels = [L.T("重選"),mode==Mode.Gif?L.T("尺寸"):L.T("標註"),confirmText];
        for (int i=0;i<3;i++)
        {
            var slot = new Rectangle(bar.Left+i*bar.Width/3,bar.Top,bar.Width/3,bar.Height);
            var ink = PixelOverlay.Key(g, slot, false, i == 2);
            TextRenderer.DrawText(g,labels[i],label,slot,ink,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
        }
        string hint = $"{box.Width} × {box.Height} px" + (bound.Count == 5 ? L.T("   方向鍵微調   Enter 確認") : L.T("   拖曳控制點微調"));
        var size = TextRenderer.MeasureText(hint,label);
        var view = MonitorBounds();
        int x = Compat.Clamp(bar.Right-size.Width,view.Left,Math.Max(view.Left, view.Right-size.Width));
        int y = bar.Top > box.Top ? Math.Max(view.Top,box.Top-size.Height-12) : Math.Min(view.Bottom-size.Height,box.Bottom+12);
        TextRenderer.DrawText(g,hint,label,new Point(x,y),PixelOverlay.Title,PixelOverlay.Header);
    }
    void Magnify(Graphics g, Rectangle limits, Rectangle plate)
    {
        const int side = 105;
        if (limits.Height < side+90 || limits.Width < side+10) return;
        int x = Compat.Clamp(mouse.X + side+28 < limits.Right ? mouse.X+18 : mouse.X-side-18,limits.Left,limits.Right-side);
        int y=plate.Top>mouse.Y?plate.Bottom+6:plate.Top-side-6;
        if(y<limits.Top || y+side>limits.Bottom)y=plate.Top>mouse.Y?mouse.Y-side-20:mouse.Y+20;
        y=Compat.Clamp(y,limits.Top,limits.Bottom-side);
        if(plate.IntersectsWith(new Rectangle(x,y,side,side)))return;
        var state = g.Save();
        g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.Half;
        g.FillRectangle(Brushes.Black,x,y,side,side);
        g.DrawImage(frozen,new Rectangle(x,y,side,side),new Rectangle(mouse.X-7,mouse.Y-7,15,15),GraphicsUnit.Pixel);
        g.Restore(state);
        g.DrawRectangle(Pens.White,x,y,side,side);
        g.DrawRectangle(Pens.Black,x+48,y+48,8,8);
        using var highlight = new Pen(PixelOverlay.Highlight);
        g.DrawRectangle(highlight,x+49,y+49,6,6);
    }
}
