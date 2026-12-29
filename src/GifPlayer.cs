using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace PixelGrab;

// Only the selected preview owns a playback clock. No timers for history tiles.
internal sealed class GifPlayer : DockPanel, IDisposable
{
    readonly DispatcherTimer timer=new(DispatcherPriority.Background);
    readonly Slider seek=new() { Minimum=0,IsMoveToPointEnabled=true,VerticalAlignment=VerticalAlignment.Center };
    readonly TextBlock time=UI.Text("",12,UI.Ink,true);
    readonly Button play;
    readonly Movie movie;
    readonly bool owns;
    readonly Image screen=new() { Stretch=System.Windows.Media.Stretch.Uniform };
    public readonly Grid Stage=new() { ClipToBounds=true, Background=UI.Brush("#18252C") };
    public int Index {get;private set;}
    int cycle;
    internal bool Playing=>timer.IsEnabled;
    long start;
    bool updating,disposed;
    double rate=1;
    public event Action? PositionChanged;
    internal static string Stamp(int ms)=>$"{ms/60000:00}:{ms/1000%60:00}.{ms%1000/10:00}";
    internal static Button Key(string text,Action run,string? hint=null)
    {
        var b=UI.Btn(text,run,tip:hint); b.Padding=new Thickness(7,3,7,3); b.Margin=new Thickness(2,1,2,1);
        b.MinHeight=25; b.FontSize=13; return b;
    }
    public GifPlayer(Movie movie,bool preview=false)
    {
        this.movie=movie; owns=preview;
        var controls=new DockPanel { Margin=new Thickness(2,0,2,0) };
        UI.Dock(this,controls,Dock.Bottom);
        play=Key("▶",Toggle,L.T("播放或暫停"));
        if(!preview)
        {
            UI.Dock(controls,EditorIcons.Compact(L.T("移到開頭"),()=>Seek(0),L.T("跳到第一格")),Dock.Left);
            UI.Dock(controls,Key("▕◀",()=>Seek(Index-1),L.T("上一格")),Dock.Left);
        }
        UI.Dock(controls,play,Dock.Left);
        if(preview)
        {
            var label=UI.Text("",12,UI.Muted);
            var size=movie.State.Size;
            label.Text=$"{size.Width} × {size.Height}   ·   {movie.Count*1000.0/movie.Duration:0.#} fps   ·   {new FileInfo(movie.State.Cells[0].File).Length/1000000.0:0.00} MB";
            label.Margin=new Thickness(4,0,2,0); label.TextWrapping=TextWrapping.NoWrap;
            UI.Dock(this,label,Dock.Top);
            SizeChanged+=(_,_)=>label.Visibility=ActualHeight>120 ? Visibility.Visible : Visibility.Collapsed;
        }
        if(!preview)
        {
            UI.Dock(controls,Key("▶▏",()=>Seek(Index+1),L.T("下一格")),Dock.Left);
            UI.Dock(controls,EditorIcons.Compact(L.T("移到結尾"),()=>Seek(movie.Count-1),L.T("跳到最後一格")),Dock.Left);
            var speed=new ComboBox { ItemsSource=new[]{"0.25×","0.5×","1×","1.5×","2×","4×"},SelectedIndex=2,Width=83,ToolTip=L.T("預覽速度，不更改成品") };
            speed.SelectionChanged+=(_,_)=> { Pause(); rate=new[]{.25,.5,1,1.5,2,4}[speed.SelectedIndex]; };
            UI.Dock(controls,speed,Dock.Right);
        }
        UI.Dock(controls,time.Space(6,0,4,0),Dock.Right);
        controls.Children.Add(seek);
        Stage.Children.Add(screen); Children.Add(Stage);
        seek.ValueChanged+=(_,_)=> { if(!updating) { int i=movie.At((int)seek.Value); if(i!=Index) Seek(i); } };
        timer.Tick+=(_,_)=>Tick();
        IsVisibleChanged+=(_,_)=> { if(!IsVisible) Pause(); else if(preview && !disposed && movie.Count>1) Toggle(); };
        Unloaded+=(_,_)=>Pause();
        Seek(0);
    }
    public void Pause() { timer.Stop(); play.Content="▶"; }
    public void Toggle()
    {
        if(timer.IsEnabled) { Pause(); return; }
        if(disposed) return;
        if(Index==movie.Count-1 && Index!=0) ShowFrame(0);
        cycle=0; start=Compat.Milliseconds-(long)(movie.Starts[Index]/rate);
        play.Content="Ⅱ"; timer.Interval=TimeSpan.FromMilliseconds(20); timer.Start();
    }
    void Tick()
    {
        try
        {
            int ms=(int)((Compat.Milliseconds-start)*rate);
            if(ms>=movie.Starts[movie.Count])
            {
                if(owns && movie.Loops>0 && ++cycle>=movie.Loops) { Seek(movie.Count-1); return; }
                start=Compat.Milliseconds; ms=0;
            }
            int index=movie.At(ms);
            if(index!=Index) ShowFrame(index);
            timer.Interval=TimeSpan.FromMilliseconds(Compat.Clamp((movie.Starts[index+1]-ms)/rate,15,250));
        }
        catch(Exception ex){ Pause(); time.Text=ex.Message; }
    }
    public void Seek(int i)
    {
        Pause();
        ShowFrame(Compat.Clamp(i,0,movie.Count-1));
    }
    void ShowFrame(int index)
    {
        using var frame=movie.Render(index);
        if(owns && (frame.Width>740 || frame.Height>480))
        {
            double k=Math.Min(740.0/frame.Width,480.0/frame.Height);
            using var reduced=new D.Bitmap(frame,Math.Max(1,(int)(k*frame.Width)),Math.Max(1,(int)(k*frame.Height)));
            screen.Source=Images.Source(reduced);
        }
        else screen.Source=Images.Source(frame);
        Index=index; updating=true;
        seek.Maximum=movie.Starts[movie.Count]-1; seek.Value=movie.Starts[index];
        updating=false;
        time.Text=$"{Stamp(movie.Starts[index])} / {Stamp(movie.Starts[movie.Count])}";
        PositionChanged?.Invoke();
    }
    public void CopyFrame() { using var bitmap=movie.Render(Index); Desktop.Copy(bitmap); }
    public void Dispose()
    {
        if(disposed)return;
        disposed=true; Pause(); screen.Source=null;
        if(owns) movie.Dispose();
    }
}
