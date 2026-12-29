using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PixelGrab;

// Native physical coordinates throughout. The window never takes keyboard focus.
internal sealed partial class Selection : Form
{
    readonly Mode mode;
    readonly Bitmap frozen;
    readonly Rectangle desktop;
    readonly List<Rectangle> windows;
    readonly List<Point> trace = [];
    readonly F.Timer cancel = new() { Interval = 25 };
    readonly TaskCompletionSource<Rectangle?> result = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly Font label = new("Microsoft JhengHei UI", 11, FontStyle.Bold);
    Rectangle box;
    Point start, mouse;
    bool drawing, escapeBound,spaceBound,repeatBound,ctrlReady,altReady;
    internal const int HomeId = 96;
    bool homeBound, confirmHome;
    internal bool HomeRequested { get; private set; }
    int hintKeys;
    bool altDown, moreHints;
    internal void UpdateHintKeys()
    {
        bool ctrl=Held(17),alt=Held(18);
        ctrlReady|=!ctrl;altReady|=!alt;
        if(!drawing && !adjusting && ink==null && altReady && alt && !altDown && !ctrl)
        {
            moreHints=!moreHints;
            Invalidate();
        }
        altDown=alt;
        if(drawing)
        {
            int state=(ctrl?1:0)+(alt?2:0)+(Held(32)?4:0);
            if(state!=hintKeys){hintKeys=state;Invalidate();}
        }
    }
    Point lastEdge;
    internal Func<int,bool> Held {get;init;}=key=>Desktop.GetAsyncKeyState(key)<0;
    internal bool DirectEdit {get;private set;}
    internal bool PinRequested {get;private set;}
    internal bool WindowPicked {get;private set;}
    internal void RepeatArea()
    {
        if(mode!=Mode.Region || drawing || ink!=null || adjusting || PreviousArea.Width<3 || PreviousArea.Height<3 ||
            !desktop.Contains(PreviousArea))return;
        box=PreviousArea;box.Offset(-desktop.Left,-desktop.Top);FinishRegion();
    }
    internal static Point Slide(Point origin,Point prev,Point now,Size size)=>new(
        origin.X+Compat.Clamp(now.X-prev.X,-origin.X,size.Width-origin.X),
        origin.Y+Compat.Clamp(now.Y-prev.Y,-origin.Y,size.Height-origin.Y));
    void ReleaseSpace()
    {
        if(spaceBound)Desktop.UnregisterHotKey(Handle,89);
        spaceBound=false;
    }
    long cancelUntil;
    bool escHeld;
    InkLayer? ink;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool OpenEditor { get; private set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Bitmap? MarkedResult { get; private set; }

    internal EditorDocument.Mark[] PendingMarks => ink?.Marks ?? [];
    internal readonly List<int> Samples = [];
    internal Rectangle PreviousArea;
    internal string ScreenShortcut="";
    internal bool SelectedScreen { get; private set; }
    internal bool SelectScreen(Rectangle screen)
    {
        if(mode!=Mode.Region || ink!=null || result.Task.IsCompleted || !Visible ||
            screen.Width<=0 || screen.Height<=0 || !desktop.Contains(screen))return false;
        screen.Offset(-desktop.Left,-desktop.Top);
        box=screen;
        SelectedScreen=true;
        FinishRegion();
        return true;
    }
    public Selection(Mode mode, Bitmap frozen, Rectangle desktop, bool precise = false, bool magnifier = false, string confirmText = "確認截圖")
    {
        this.precise = (mode is Mode.Region or Mode.Gif) && precise;
        this.magnify = mode == Mode.Color || this.precise || (mode == Mode.Region && magnifier);
        this.confirmText = L.T(confirmText);
        this.mode = mode; this.frozen = frozen; this.desktop = desktop;
        windows = mode == Mode.Window ? Desktop.Windows(desktop) : [];
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false; TopMost = true; Bounds = desktop;
        Cursor = Cursors.Cross; DoubleBuffered = true;
        mouse = PointToClientSafe(F.Cursor.Position);
        MoveTo(mouse);
        cancel.Tick += (_, _) =>
        {
            if(mode==Mode.Region) UpdateHintKeys();
            bool down = !escapeBound && Desktop.GetAsyncKeyState(27) < 0;
            if (down && !escHeld) RequestCancel();
            escHeld = down;
            if (SystemInformation.VirtualScreen != desktop) Close();
            if (cancelUntil != 0 && Compat.Milliseconds > cancelUntil) { cancelUntil = 0; Invalidate(); }
        };
    }
    Point PointToClientSafe(Point point) => new(point.X - desktop.X, point.Y - desktop.Y);
    public Task<Rectangle?> Choose()
    {
        if(mode==Mode.Region)
        {
            ctrlReady=!Held(17);altDown=Held(18);altReady=!altDown;
        }
        Show(); Desktop.SetWindowPos(Handle, new IntPtr(-1), desktop.X, desktop.Y, desktop.Width, desktop.Height, 0x10);
        escapeBound = Desktop.RegisterHotKey(Handle, 88, 0x4000, 27);
        if (mode is Mode.Region or Mode.Window or Mode.Free or Mode.Mark or Mode.Scroll or Mode.Ocr)
            homeBound = Desktop.RegisterHotKey(Handle, HomeId, 0x4000, (uint)Keys.Home);
        if(mode==Mode.Region && desktop.Contains(PreviousArea) && PreviousArea.Width>=3 && PreviousArea.Height>=3)
            repeatBound=Desktop.RegisterHotKey(Handle,90,0x4000,82);
        if(mode==Mode.Color) BindAdjust();
        if(mode==Mode.Gif && precise && desktop.Contains(PreviousArea) && PreviousArea.Width>=8 && PreviousArea.Height>=8)
        {
            box=PreviousArea; box.Offset(-desktop.X,-desktop.Y);
            mouse=new Point(box.X+box.Width/2,box.Y+box.Height/2);
            BeginAdjust();
        }
        cancel.Start();
        return result.Task;
    }
    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle |= 0x08000080; return cp; } }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x21) { m.Result = new IntPtr(3); return; }
        if(m.Msg==0x312)
        {
            int key=(int)m.WParam;
            if(key==HomeId)
            {
                if(homeBound && !result.Task.IsCompleted) RequestCancel(home:true);
            }
            else if(key==88)RequestCancel();
            else if(key==90)RepeatArea();
            else if(key!=89)AdjustKey(key);
            return;
        }
        base.WndProc(ref m);
    }
    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        cancel.Stop(); ReleaseSpace();if(repeatBound)Desktop.UnregisterHotKey(Handle,90); StopAdjust(); if (escapeBound) Desktop.UnregisterHotKey(Handle, 88);
        if(homeBound) Desktop.UnregisterHotKey(Handle,HomeId);
        result.TrySetResult(null); base.OnFormClosed(e);
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { ink?.Dispose(); cancel.Dispose(); label.Dispose();capFont.Dispose(); }
        base.Dispose(disposing);
    }
    public static Rectangle Between(Point a, Point b) => Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
    void MoveTo(Point p)
    {
        mouse = new Point(Compat.Clamp(p.X, 0, desktop.Width - 1), Compat.Clamp(p.Y, 0, desktop.Height - 1));
        if (mode == Mode.Window) box = windows.FirstOrDefault(r => r.Contains(mouse));
        else if (mode == Mode.Color) box = new Rectangle(mouse, new Size(1, 1));
        else if (drawing)
        {
            var edge = new Point(Compat.Clamp(p.X, 0, desktop.Width), Compat.Clamp(p.Y, 0, desktop.Height));
            if(spaceBound && (box.Width>0 || box.Height>0) && Held(32))
            {
                var next=Slide(start,lastEdge,edge,desktop.Size);
                box.Offset(next.X-start.X,next.Y-start.Y);start=next;
            }
            else box = Between(start, edge);
            lastEdge=edge;
            if (mode == Mode.Free && (trace.Count == 0 || trace[trace.Count - 1] != edge)) trace.Add(edge);
        }
        Invalidate();
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (adjusting) AdjustMove(e.Location);
        else if (ink == null) MoveTo(e.Location);
        else if (ink.Drawing) { ink.Move(e.Location, false); Invalidate(box); }
    }
    void RequestCancel(bool home=false)
    {
        if (!home && adjustingDrag) { adjustingDrag = false; Capture = false; box = original; PlaceBar(); return; }
        if (ink?.Drawing == true) { ink.CancelStroke(); Capture = false; Invalidate(); return; }
        if (ink?.HasWork == true && (Compat.Milliseconds > cancelUntil || confirmHome != home))
        {
            confirmHome = home;
            cancelUntil = Compat.Milliseconds + 3500; Invalidate(); return;
        }
        HomeRequested = home;
        Close();
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if(mode==Mode.Region && e.Button==MouseButtons.Middle && !drawing && ink==null && !adjusting)
        {
            var hit=Desktop.Windows(desktop).FirstOrDefault(r=>r.Contains(e.Location));
            if(!hit.IsEmpty){WindowPicked=true;box=hit;FinishRegion();}
            return;
        }
        if (e.Button == MouseButtons.Right) { RequestCancel(); return; }
        if (e.Button != MouseButtons.Left) return;
        cancelUntil = 0;
        if (adjusting) { AdjustDown(e.Location); return; }
        if (ink != null)
        {
            int choice = ink.Down(e.Location);
            if (choice >= 5)
            {
                OpenEditor = choice == 5; if (!OpenEditor) MarkedResult = ink.Extract(); result.TrySetResult(box); Close(); return;
            }
            Capture = ink.Drawing; Invalidate(); return;
        }
        if(mode==Mode.Region)
        {
            moreHints=false;
            ctrlReady|=!Held(17);altReady|=!Held(18);
            spaceBound=Desktop.RegisterHotKey(Handle,89,0x4000,32);
        }
        start = lastEdge = e.Location; drawing = true; Capture = true; trace.Clear(); MoveTo(start);
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (adjusting)
        {
            if (adjustingDrag && e.Button == MouseButtons.Left)
            {
                AdjustMove(e.Location); adjustingDrag = false; Capture = false; PlaceBar();
            }
            return;
        }
        if (ink != null) { ink.Move(e.Location, true); Capture = false; Invalidate(); return; }
        if (!drawing || e.Button != MouseButtons.Left) return;
        MoveTo(e.Location); ReleaseSpace(); drawing = false; Capture = false;
        if (mode == Mode.Free)
        {
            if (trace.Count < 3) { trace.Clear(); Invalidate(); return; }
            using var shape = new GraphicsPath();
            shape.AddPolygon(trace.ToArray()); box = Rectangle.Ceiling(shape.GetBounds());
        }
        if (box.Width < 1 || box.Height < 1) return;
        if ((mode is Mode.Region or Mode.Mark) && (box.Width < 3 || box.Height < 3))
        { box = Rectangle.Empty; Invalidate(); return; }
        if(mode==Mode.Color && Desktop.GetAsyncKeyState(16)<0)
        { Samples.Add(frozen.GetPixel(mouse.X,mouse.Y).ToArgb()); Invalidate(); return; }
        if(mode==Mode.Gif && (box.Width<8 || box.Height<8)) { box=Rectangle.Empty; Invalidate(); return; }
        if (mode == Mode.Mark) { StartInk(); return; }
        if(mode==Mode.Region)
        {
            DirectEdit=OpenEditor=ctrlReady && Held(17);
            PinRequested=!OpenEditor && altReady && Held(18);
            if(OpenEditor || PinRequested){FinishRegion();return;}
        }
        if (precise) { BeginAdjust(); return; }
        FinishRegion();
    }
    public Bitmap Extract(Rectangle rect)
    {
        if (mode != Mode.Free) return frozen.Clone(rect, D.Imaging.PixelFormat.Format32bppArgb);
        var image = new Bitmap(rect.Width, rect.Height);
        using var g = Graphics.FromImage(image);
        using var path = new GraphicsPath();
        path.AddPolygon(trace.Select(p => new Point(p.X - rect.X, p.Y - rect.Y)).ToArray());
        g.SetClip(path); g.DrawImageUnscaled(frozen, -rect.X, -rect.Y);
        return image;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.DrawImageUnscaled(frozen, 0, 0);
        using var shade = new SolidBrush(Color.FromArgb(102, 6, 16, 25));
        using var edge = new Pen(PixelOverlay.Line, 4);
        using var guide = new Pen(PixelOverlay.Highlight, 2);
        using var path = new GraphicsPath();
        if (mode == Mode.Free && trace.Count >= 3) path.AddPolygon(trace.ToArray());
        else if (mode != Mode.Free && box.Width > 0 && box.Height > 0) path.AddRectangle(box);
        if (mode != Mode.Color)
        {
            var save = g.Save();
            if (path.PointCount > 0) g.SetClip(path, CombineMode.Exclude);
            g.FillRectangle(shade, ClientRectangle); g.Restore(save);
            if (path.PointCount > 0) { g.DrawPath(edge, path); g.DrawPath(guide, path); }
        }
        if (ink != null)
        {
            ink.Paint(g, label);
            if (cancelUntil > 0)
                TextRenderer.DrawText(g, confirmHome ? L.T("再按 Home 捨棄標註並開啟 PixelGrab") : L.T("已有標註，再按一次 Esc 或右鍵才會捨棄"), label,
                    new Point(box.Left, Math.Max(0, box.Top - 28)), PixelOverlay.Rgb(UI.Skin.OnPrimary), PixelOverlay.Highlight);
            return;
        }
        if (adjusting) { PaintAdjust(g); if (!adjustingDrag) return; }
        var limits=Screen.FromPoint(new Point(desktop.X+mouse.X,desktop.Y+mouse.Y)).Bounds;
        limits.Offset(-desktop.X,-desktop.Y);
        PaintHint(g,limits);
    }
}
