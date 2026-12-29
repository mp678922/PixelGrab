using System.Drawing;
using System.Numerics;

namespace PixelGrab;

// Keep the order of marks, including redactions. Editing a label replays later marks
// on top of the replacement, without cutting a rectangle out of the screenshot.
internal sealed class EditorDocument : IDisposable
{
    internal abstract record Edit;
    internal sealed record Mark(Tool Tool, Point[] Path, Color Color, int Width, string Text = "", int Index = 0,
        TextStyle? Style = null, int Feather = 0, bool Filled = false, PartyArt? Art = null) : Edit
    {
        public Point Origin => Path[0];
        internal Mark Adapt(Bitmap image)=>Art is {Kind:PartyKind.Drama} art
            ?this with {Art=art with {Tone=new EffectTone(image,Selection.Between(Path[0],Path[1]),art)}}:this;
        public TextStyle Lettering => Style ?? TextStyle.FromLegacy(Width, Color);
        public void Paint(Bitmap target, Bitmap clean)
        {
            if (Art != null) Art.Paint(target, Path, Width);
            else Images.Draw(target, clean, Tool, Path, Color, Width, Text, Index, Style, Feather, Filled);
        }
    }
    internal sealed record Transform(Rectangle Source, Size Result, bool Rotate) : Edit
    {
        public Matrix3x2 Matrix => Rotate ? new(0, 1, -1, 0, Source.Height, 0) :
            Matrix3x2.CreateTranslation(-Source.X, -Source.Y) *
            Matrix3x2.CreateScale((float)Result.Width / Source.Width, (float)Result.Height / Source.Height);
        public Bitmap Apply(Bitmap image)
        {
            if (Rotate)
            {
                var rotated = (Bitmap)image.Clone();
                rotated.RotateFlip(RotateFlipType.Rotate90FlipNone);
                return rotated;
            }
            return Source.Size == Result ? image.Clone(Source, D.Imaging.PixelFormat.Format32bppArgb) : Images.Resize(image, Result);
        }
    }

    internal sealed record Label(int Id, Mark Mark, Matrix3x2 ToCanvas, Rectangle Bounds)
    {
        public Point Map(Point p, bool inverse = false)
        {
            var matrix = ToCanvas;
            if (inverse) Matrix3x2.Invert(ToCanvas, out matrix);
            var v = Vector2.Transform(new Vector2(p.X, p.Y), matrix);
            return Point.Round(new PointF(v.X, v.Y));
        }
        public Point[] Handles => Mark.Tool switch
        {
            Tool.Party when Mark.Art?.Kind != PartyKind.Brush => BoxHandles.Around(Bounds),
            Tool.Line or Tool.Arrow => [Map(Mark.Origin), Map(Mark.Path[Mark.Path.Length - 1])],
            Tool.Box or Tool.Ellipse or Tool.Mask or Tool.Pixelate or Tool.Blur => BoxHandles.Around(Bounds),
            _ => []
        };
        public Mark Moved(Point delta, Size size)
        {
            var dest = BoxHandles.Shift(Bounds, delta, size);
            if (dest == Bounds) return Mark;
            var start = Map(Mark.Origin);
            start.Offset(dest.X - Bounds.X, dest.Y - Bounds.Y);
            var local = Map(start, true) - new Size(Mark.Origin);
            var shift = new Size(local);
            return Mark with { Path = Mark.Path.Select(p => p + shift).ToArray() };
        }
        public Mark Drag(int handle, Point start, Point end, Size size)
        {
            if (handle < 0) return Moved(new(end.X - start.X, end.Y - start.Y), size);
            if (Mark.Art is {Sticker:true} art && handle==8)
            {
                var center=Center;
                double Angle(Point p)=>Math.Atan2(p.Y-center.Y,p.X-center.X);
                return Mark with {Art=art with {Angle=(float)((art.Angle+(Angle(end)-Angle(start))*180/Math.PI)%360)}};
            }
            if (Mark.Tool is Tool.Arrow or Tool.Line)
            {
                var path = new[] { Mark.Origin, Mark.Path[Mark.Path.Length - 1] };
                path[handle] = Map(end, true);
                return path[0] == path[1] ? Mark : Mark with { Path = path };
            }
            var bounds = BoxHandles.Resize(Bounds, handle, end);
            if(Mark.Art?.Sticker==true && Bounds.Width>0 && Bounds.Height>0){
                double f=handle is 1 or 5 ? bounds.Height/(double)Bounds.Height : bounds.Width/(double)Bounds.Width;
                if(handle is 0 or 2 or 4 or 6)f=Math.Max(f,bounds.Height/(double)Bounds.Height);
                return Scaled(f,handle);
            }
            return Mark with { Path = [Map(bounds.Location, true), Map(new(bounds.Right, bounds.Bottom), true)] };
        }
        public Point Center=>new(Bounds.Left+Bounds.Width/2,Bounds.Top+Bounds.Height/2);
        public Mark Scaled(double factor,int handle=-1)
        {
            int w=Math.Max(1,Bounds.Width),h=Math.Max(1,Bounds.Height);
            factor=Compat.Clamp(factor,Math.Min(1,8d/Math.Min(w,h)),Math.Max(1,8192d/Math.Max(w,h)));
            int nw=(int)Math.Round(w*factor),nh=(int)Math.Round(h*factor);
            int x=handle is 0 or 6 or 7?Bounds.Right-nw:handle is 2 or 3 or 4?Bounds.Left:Center.X-nw/2;
            int y=handle is 0 or 1 or 2?Bounds.Bottom-nh:handle is 4 or 5 or 6?Bounds.Top:Center.Y-nh/2;
            return Mark with {Path=[Map(new(x,y),true),Map(new(x+nw,y+nh),true)]};
        }
        public bool Contains(Point p, int tolerance)
        {
            if(Mark.Art is {Sticker:true,Angle:not 0} art){
                double a=art.Angle*Math.PI/180,dx=p.X-Center.X,dy=p.Y-Center.Y;
                p=new(Center.X+(int)Math.Round(dx*Math.Cos(a)+dy*Math.Sin(a)),Center.Y+(int)Math.Round(dy*Math.Cos(a)-dx*Math.Sin(a)));
            }
            var test = Bounds; test.Inflate(tolerance, tolerance);
            if (!test.Contains(p)) return false;
            if (Mark.Tool is Tool.Arrow or Tool.Line or Tool.Pen or Tool.Highlight || Mark.Art?.Kind==PartyKind.Brush)
            {
                var v = new Vector2(p.X, p.Y);
                var first = Map(Mark.Origin);
                var a = new Vector2(first.X, first.Y);
                float radius = (Mark.Tool == Tool.Highlight ? 2f : .5f) * Mark.Width *
                    new Vector2(ToCanvas.M11, ToCanvas.M12).Length() + tolerance;
                if (Vector2.Distance(a, v) <= radius) return true;
                foreach (var raw in Mark.Path.Skip(1))
                {
                    var pt = Map(raw); var b = new Vector2(pt.X, pt.Y);
                    var ab = b - a;
                    float u = Compat.Clamp(Vector2.Dot(v - a, ab) / Math.Max(1, ab.LengthSquared()), 0, 1);
                    if (Vector2.Distance(a + u * ab, v) <= radius) return true;
                    a = b;
                }
                return false;
            }
            return true;
        }
    }

    readonly Bitmap original;
    Bitmap clean;
    public Bitmap Image { get; private set; }
    readonly List<Edit[]> undo = [], redo = [];
    Edit[] edits = [];
    public object Revision => edits;
    internal Edit[] Recipe => edits;
    internal Bitmap Replay(Edit[] recipe)
    {
        var (result,basis) = Render(recipe);
        if (basis != original) basis.Dispose();
        return result;
    }
    public bool HasEdits => edits.Length > 0;
    readonly Dictionary<int, Label> labels = [];
    public bool CanUndo => undo.Count != 0;
    public bool CanRedo => redo.Count != 0;
    public int NextNumber => 1 + edits.OfType<Mark>().Where(m => m.Tool == Tool.Number).Select(m => m.Index).DefaultIfEmpty().Max();
    public EditorDocument(Bitmap source)
    {
        original = clean = source;
        Image = (Bitmap)source.Clone();
    }

    public Label? GetLabel(int id, Mark? preview = null) => GetObject(id, preview) is { Mark.Tool: Tool.Text } item ? item : null;
    public Label? GetObject(int id, Mark? preview = null)
    {
        if (id < 0 || id >= edits.Length || edits[id] is not Mark mark || mark.Tool == Tool.Eraser) return null;
        if (mark.Art?.Kind is PartyKind.Drink or PartyKind.Warp) return null;
        if (preview == null && labels.TryGetValue(id, out var cached)) return cached;
        mark = preview ?? mark;
        var map = Matrix3x2.Identity;
        for (int i = id + 1; i < edits.Length; i++)
            if (edits[i] is Transform t) map *= t.Matrix;
        var label = new Label(id, mark, map, Rectangle.Empty);
        Rectangle bounds;
        if (mark.Tool == Tool.Text)
        {
            var corner = mark.Origin + mark.Lettering.Measure(mark.Text);
            bounds = Selection.Between(label.Map(mark.Origin), label.Map(corner));
        }
        else
        {
            var min = new Point(mark.Path.Min(p => p.X), mark.Path.Min(p => p.Y));
            var max = new Point(mark.Path.Max(p => p.X), mark.Path.Max(p => p.Y));
            int pad = mark.Tool switch { Tool.Number => mark.Width + 12, Tool.Highlight => 2 * mark.Width, Tool.Pen => mark.Width / 2 + 1, Tool.Party when mark.Art?.Kind==PartyKind.Brush => mark.Width/2, _ => 0 };
            bounds = Selection.Between(label.Map(min - new Size(pad,pad)), label.Map(max + new Size(pad,pad)));
        }
        label = label with { Bounds = bounds };
        if (preview == null) labels[id] = label;
        return label;
    }

    public Label? Pick(Point p, int tolerance = 4)
    {
        for (int i = edits.Length - 1; i >= 0; i--)
            if (GetObject(i) is Label item && item.Contains(p, tolerance)) return item;
        return null;
    }
    public int Duplicate(int id,Mark? placed=null)
    {
        var item = GetObject(id) ?? throw new ArgumentException(L.T("請先選取物件"));
        var clone = placed ?? item.Moved(new(16,16), Image.Size);
        if (clone == item.Mark) clone = item.Moved(new(-16,-16), Image.Size);
        if (clone.Tool == Tool.Number) clone = clone with { Index = NextNumber };
        Edit[] next = [..edits.Take(id+1), clone, ..edits.Skip(id+1)];
        var (result, basis) = Render(next, adapt:id+1);
        Push(next, result, basis);
        return id + 1;
    }

    public Label? Hit(Point point)
    {
        for (int i = edits.Length - 1; i >= 0; i--)
            if (GetLabel(i) is Label label && label.Bounds.Contains(point)) return label;
        return null;
    }

    // The only persistent bitmaps are the original, transformed clean pixels and
    // current composite. Undo/redo snapshots share immutable edit records.
    (Bitmap image, Bitmap basis) Render(Edit[] history, int replace = -1, Mark? replacement = null, int adapt = -1)
    {
        Bitmap basis = original, result = (Bitmap)original.Clone();
        try
        {
            for (int i = 0; i < history.Length; i++)
            {
                var action = i == replace ? replacement : history[i];
                if (action is Mark mark){
                    // Sample the composite before this edit, never the sticker being moved.
                    if(i==adapt)history[i]=mark=mark.Adapt(result);
                    else if(i==replace)mark=mark.Adapt(result);
                    mark.Paint(result,basis);
                }
                if (action is Transform change)
                {
                    var output = change.Apply(result);
                    result.Dispose(); result = output;
                    var next = change.Apply(basis);
                    if (basis != original) basis.Dispose();
                    basis = next;
                }
            }
            return (result, basis);
        }
        catch
        {
            result.Dispose();
            if (basis != original) basis.Dispose();
            throw;
        }
    }
    public Bitmap PreviewLabel(int id, Mark? replacement)
    {
        var (preview, basis) = Render(edits, id, replacement);
        if (basis != original) basis.Dispose();
        return preview;
    }
    public Bitmap Preview(Mark mark)
    {
        var result = (Bitmap)Image.Clone();
        try { mark.Paint(result, clean); return result; }
        catch { result.Dispose(); throw; }
    }
    void Show(Edit[] history, Bitmap result, Bitmap basis)
    {
        Image.Dispose();
        if (clean != original && clean != basis) clean.Dispose();
        Image = result; clean = basis; edits = history; labels.Clear();
    }
    void Push(Edit[] next, Bitmap result, Bitmap basis)
    {
        undo.Add(edits);
        if (undo.Count > 32) undo.RemoveAt(0);
        redo.Clear();
        Show(next, result, basis);
    }
    public int Add(Mark mark)
    {
        mark=mark.Adapt(Image);
        Push([.. edits, mark], Preview(mark), clean);
        return edits.Length - 1;
    }
    internal void AddGroup(Mark[] group)
    {
        var result=(Bitmap)Image.Clone();
        try {
            for(int i=0;i<group.Length;i++){
                group[i]=group[i].Adapt(result);
                group[i].Paint(result,clean);
            }
        }
        catch { result.Dispose(); throw; }
        Push([..edits,..group],result,clean);
    }
    public void ChangeLabel(int id, Mark? mark)
    {
        if (GetObject(id) == null) throw new ArgumentException(L.T("找不到標註"));
        Edit[] next = mark == null ? [.. edits.Take(id), .. edits.Skip(id+1)] : (Edit[])edits.Clone();
        if (mark != null) next[id] = mark;
        var (result, basis) = Render(next,adapt:mark==null?-1:id);
        Push(next, result, basis);
    }
    internal void ApplyParty(Edit[] next)
    {
        if(edits.SequenceEqual(next))return;
        var (result,basis)=Render(next);
        Push(next,result,basis);
    }
    internal void ClearParty(bool drinksOnly=false)=>ApplyParty(edits.Where(e=>
        e is not Mark {Art:{} art} || (drinksOnly && art.Kind!=PartyKind.Drink)).ToArray());
    void TransformImage(Transform change)
    {
        var result = change.Apply(Image);
        Bitmap next;
        try { next = change.Apply(clean); }
        catch { result.Dispose(); throw; }
        Push([.. edits, change], result, next);
    }
    public void Crop(Rectangle area) => TransformImage(new(area, area.Size, false));
    public void Rotate() => TransformImage(new(new(Point.Empty, Image.Size), new(Image.Height, Image.Width), true));
    public void Resize(Size size) => TransformImage(new(new(Point.Empty, Image.Size), size, false));
    public void MoveHistory(bool forward)
    {
        var from = forward ? redo : undo;
        if (from.Count == 0) return;
        var next = from[from.Count - 1];
        var (image, basis) = Render(next);
        (forward ? undo : redo).Add(edits);
        from.RemoveAt(from.Count - 1);
        Show(next, image, basis);
    }
    public void Dispose()
    {
        Image.Dispose();
        if (clean != original) clean.Dispose();
        original.Dispose();
    }
}
