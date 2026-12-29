using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using Edit=PixelGrab.EditorDocument.Edit;

namespace PixelGrab;

internal sealed class Movie : IDisposable
{
    internal sealed record Layer(string Name,Edit[] Recipe,Rectangle Zoom=default)
    {
        static long serial;
        internal long Order { get; }=Interlocked.Increment(ref serial);
    }
    internal sealed record Cel(string File,int Frame,int Delay,Layer[] Layers,MouseSample? Mouse=null,bool Cut=false,Size BaseSize=default);
    internal sealed record Plan(Cel[] Cells,Size Size,bool Highlight=false,bool Clicks=false,bool Pointer=false);
    internal Plan State { get; private set; }
    readonly List<Plan> undo=[], redo=[];
    readonly Dictionary<string,GifSource> sources=new(StringComparer.OrdinalIgnoreCase);
    readonly string original;
    public int Count=>State.Cells.Length;
    public int Duration=>State.Cells.Sum(f=>f.Delay);
    public int Loops { get; }
    public bool Dirty=>undo.Count>0;
    public int[] Starts {get;private set;}=[];
    Movie(Movie parent)
    {
        original=parent.original; State=parent.State; Starts=parent.Starts; Loops=parent.Loops;
    }
    internal Movie Snapshot()=>new(this);
    public Movie(string path,MouseSample[]? points=null)
    {
        original=path;
        try
        {
            var gif=Source(path);
            Loops=gif.Loops;
            int sample=0,time=0;
            var cells=new List<Cel>();
            for(int i=0;i<gif.Count;i++)
            {
                int end=time+gif.Delay(i);
                do
                {
                    while(points!=null && sample<points.Length && points[sample].Time<=time) sample++;
                    int next=points!=null && sample<points.Length ? Math.Min(end,points[sample].Time):end;
                    cells.Add(new(path,i,next-time,[],sample>0?points![sample-1]:null));
                    time=next;
                } while(time<end);
            }
            State=new(cells.ToArray(),gif.Size);
            Times();
        }
        catch { Dispose(); throw; }
    }
    GifSource Source(string file)
    {
        if(!sources.TryGetValue(file,out var src)) sources[file]=src=new GifSource(file);
        return src;
    }
    void Times()
    {
        int t=0; Starts=new int[Count+1];
        for(int i=0;i<Count;i++) Starts[i+1]=t=checked(t+State.Cells[i].Delay);
    }
    public int At(int ms)
    {
        int i=Array.BinarySearch(Starts,ms);
        return Compat.Clamp(i<0 ? ~i-1 : i,0,Count-1);
    }
    public void Change(Plan next)
    {
        if(next.Cells.Length==0) throw new InvalidOperationException(L.T("請至少留下一格。"));
        if(next.Cells.Length>120000 || next.Cells.Sum(f=>(long)f.Delay)>86400000) throw new InvalidOperationException(L.T("時間軸太長，請縮短片段。"));
        if(next.Size.Width<1 || next.Size.Height<1 || (long)next.Size.Width*next.Size.Height>20000000 || Math.Max(next.Size.Width,next.Size.Height)>16384)
            throw new ArgumentException(L.T("畫面尺寸過大，請縮小。"));
        undo.Add(State);
        while(undo.Count>60 || undo.Count>1 && undo.Sum(x=>x.Cells.Length)>400000) undo.RemoveAt(0);
        redo.Clear(); State=next; Times();
    }
    public void History(bool forward)
    {
        var from=forward?redo:undo;
        if(from.Count==0) return;
        (forward?undo:redo).Add(State);
        State=from[from.Count-1]; from.RemoveAt(from.Count-1); Times();
    }
    public void Replace(int a,int b,IEnumerable<Cel> data)
    {
        Change(State with {Cells=State.Cells.Take(a).Concat(data).Concat(State.Cells.Skip(b+1)).ToArray()});
    }
    public void Move(int a,int b,int target)
    {
        if(target>=a && target<=b+1) return;
        var cells=State.Cells.ToList();
        var block=cells.GetRange(a,b-a+1);
        cells.RemoveRange(a,block.Count); cells.InsertRange(target>a ? target-block.Count:target,block);
        Change(State with {Cells=cells.ToArray()});
    }
    public void Import(string file,int at)
    {
        if(Path.GetExtension(file).Equals(".gif",StringComparison.OrdinalIgnoreCase))
        {
            var src=Source(file);
            Replace(at,at-1,Enumerable.Range(0,src.Count).Select(i=>new Cel(file,i,src.Delay(i),[],Cut:i==0,BaseSize:State.Size)));
        }
        else
        {
            using var img=Image.FromFile(file);
            if((long)img.Width*img.Height>20000000) throw new ArgumentException(L.T("插圖尺寸太大。"));
            Replace(at,at-1,[new(file,-1,1000,[],Cut:true,BaseSize:State.Size)]);
        }
    }
    public void LayerRange(Layer layer,int a,int b)
    {
        Change(State with {Cells=State.Cells.Select((c,i)=>
        {
            var layers=c.Layers.Where(l=>l!=layer);
            return c with { Layers=(i>=a && i<=b?layers.Append(layer):layers).OrderBy(l=>l.Order).ToArray() };
        }).ToArray()});
    }
    public void ApplyRecipe(Edit[] edits,int a,int b)
    {
        if(edits.Length==0) return;
        Size size=State.Size;
        bool transform=false;
        foreach(var change in edits.OfType<EditorDocument.Transform>()) { size=change.Result; transform=true; }
        if(transform && (a!=0 || b!=Count-1)) throw new InvalidOperationException(L.T("裁切、旋轉及調整尺寸需先選取整段，以保持畫格尺寸一致。"));
        var layer=new Layer(transform?L.T("畫面變換"):L.T("標註"),edits);
        Change(State with {Size=size,Cells=State.Cells.Select((c,i)=>i<a || i>b?c:c with {Layers=c.Layers.Append(layer).ToArray()}).ToArray()});
    }
    static Bitmap Fit(Bitmap source,Size size)
    {
        var result=new Bitmap(size.Width,size.Height);
        using var g=Graphics.FromImage(result);
        g.Clear(Color.White);
        double k=Math.Min((double)size.Width/source.Width,(double)size.Height/source.Height);
        int w=Math.Max(1,(int)(source.Width*k)), h=Math.Max(1,(int)(source.Height*k));
        g.DrawImage(source,(size.Width-w)/2,(size.Height-h)/2,w,h);
        return result;
    }
    public Bitmap Render(int index)
    {
        var cel=State.Cells[index];
        var raw=cel.Frame<0 ? new Bitmap(cel.File):Source(cel.File).Frame(cel.Frame);
        var size=cel.BaseSize.IsEmpty ? Source(original).Size : cel.BaseSize;
        Bitmap bmp;
        if(raw.Size==size && cel.Frame>=0) bmp=raw;
        else { using(raw) bmp=Fit(raw,size); }
        try
        {
            if(cel.Mouse is {X:>=0} m && (State.Clicks || State.Highlight || State.Pointer))
            {
                using var g=Graphics.FromImage(bmp);
                g.SmoothingMode=SmoothingMode.AntiAlias;
                if(State.Highlight)
                {
                    using var glow=new SolidBrush(Color.FromArgb(114,255,213,30));
                    g.FillEllipse(glow,m.X-25,m.Y-25,50,50);
                }
                if(State.Clicks && m.Button!=0)
                {
                    using var pen=new Pen(m.Button==1?Color.DeepSkyBlue:Color.OrangeRed,4);
                    g.DrawEllipse(pen,m.X-17,m.Y-17,34,34);
                }
                if(State.Pointer)
                {
                    Point[] arrow=[new(m.X,m.Y),new(m.X+4,m.Y+26),new(m.X+10,m.Y+18),new(m.X+21,m.Y+17)];
                    g.FillPolygon(Brushes.White,arrow); g.DrawPolygon(Pens.Black,arrow);
                }
            }
            foreach(var layer in cel.Layers)
            {
                if(!layer.Zoom.IsEmpty)
                {
                    var area=Rectangle.Intersect(layer.Zoom,new Rectangle(Point.Empty,bmp.Size));
                    if(area.Width<2 || area.Height<2) continue;
                    using var part=bmp.Clone(area,bmp.PixelFormat);
                    using var g=Graphics.FromImage(bmp);
                    var dest=new Rectangle(area.X-area.Width/2,area.Y-area.Height/2,area.Width*2,area.Height*2);
                    g.DrawImage(part,dest);
                    g.DrawRectangle(Pens.Gold,dest);
                }
                else
                {
                    using var doc=new EditorDocument(bmp);
                    bmp=doc.Replay(layer.Recipe);
                }
            }
            if(bmp.Size!=State.Size)
            {
                var fit=Fit(bmp,State.Size); bmp.Dispose(); bmp=fit;
            }
            return bmp;
        }
        catch { bmp.Dispose(); throw; }
    }
    internal record ExportOptions(int Width,int MaxFps,int Loops,long Limit,bool Lite);
    public (int Width,int Frames,long Bytes) Export(Stream stream,ExportOptions options,CancellationToken cancel,IProgress<int>? progress=null)
    {
        if(!stream.CanSeek) throw new InvalidOperationException(L.T("需要可定位的輸出檔。"));
        if(options.Width<0 || options.Width>16384) throw new ArgumentException(L.T("寬度不符。"));
        int width=options.Width==0?State.Size.Width:options.Width;
        int fps=options.MaxFps;
        for(int pass=0;pass<10;pass++)
        {
            stream.SetLength(0); stream.Position=0;
            var gif=new GifWriter(stream,options.Loops,options.Lite || pass>=2);
            int height=Math.Max(1,(int)Math.Round(width*(double)State.Size.Height/State.Size.Width));
            if((long)width*height>20000000) throw new ArgumentException(L.T("輸出尺寸過大。"));
            int next=0;
            for(int i=0;i<Count;i++)
            {
                cancel.ThrowIfCancellationRequested();
                int ms=Starts[i];
                if(ms<next) continue;
                using var full=Render(i);
                using var flat=Fit(full,new Size(width,height));
                gif.Add(flat,ms);
                if(fps>0) next=Math.Max(next+1000/fps,ms+500/fps);
                if(i%5==0) progress?.Report(i*100/Count);
                if(options.Limit>0 && stream.Length+1>options.Limit) break;
            }
            gif.Finish(Duration);
            if(options.Limit<=0 || stream.Length<=options.Limit) return (width,gif.Written,stream.Length);
            if(pass>=4) fps=fps==0 ? 12:Math.Max(3,fps-3);
            width=Math.Max(Math.Min(width,64),(int)(width*.82));
        }
        throw new IOException(L.T("無法在指定容量內匯出，請縮短片段或提高容量。"));
    }
    public void Dispose() { foreach(var source in sources.Values) source.Dispose(); sources.Clear(); }
}
