using System.Windows;
using System.Windows.Controls;
using System.Drawing;
using System.Threading;

namespace PixelGrab;

internal sealed record RecordingOptions
{
    public int Fps { get; set; } = 10;
    public int Width { get; set; } = 960;
    public int Seconds { get; set; }
    public int Countdown { get; set; } = 3;
    public int Limit { get; set; }
    public int Loops { get; set; }
    public bool Lite { get; set; }
    public bool CanRepeat(Rectangle desktop) => Last.Width>=8 && Last.Height>=8 && desktop.Contains(Last)
        && F.Screen.AllScreens.Any(screen=>screen.Bounds.IntersectsWith(Last));
    public bool Cursor { get; set; }
    public bool Effects { get; set; }
    public Rectangle Last { get; set; }
}

internal sealed class RecordingSetup : Window
{
    public RecordingSetup(RecordingOptions opt, Action save, bool start)
    {
        UI.Surface(this,L.T("PixelGrab   /   GIF 錄製"),482,445);
        MinWidth=400; MinHeight=380;
        var root=new DockPanel { Margin=new Thickness(19,10,19,16) };
        Content=root;
        var foot=new StackPanel { Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right };
        UI.Dock(root,foot,Dock.Bottom);
        var body=new StackPanel();
        root.Children.Add(new ScrollViewer { Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto });
        body.Children.Add(UI.Text(start ? L.F("錄製範圍    {0} × {1} px", opt.Last.Width, opt.Last.Height) : L.T("回到設定後按「套用設定」生效"),17,UI.Ink,true));
        var presets=new System.Windows.Controls.Primitives.UniformGrid { Columns=3, Margin=new Thickness(0,8,0,8) };
        body.Children.Add(presets);
        var presetInfo=UI.Text("",13,UI.Accent,true);
        body.Children.Add(presetInfo.Space(0,3,0,10));
        var advanced=new StackPanel();
        TextBox Number(string label,int value)
        {
            var row=new DockPanel { Margin=new Thickness(0,2,0,2) };
            var field=new TextBox { Text=value.ToString(),Width=90,MaxLength=5,TextAlignment=TextAlignment.Center };
            UI.Dock(row,field,Dock.Right); row.Children.Add(UI.Text(label,13)); advanced.Children.Add(row);
            return field;
        }
        CheckBox Toggle(string name,bool value)
        {
            var check=new CheckBox { Content=name,IsChecked=value, Margin=new Thickness(0,4,0,4) };
            advanced.Children.Add(check); return check;
        }
        var fps=Number(L.T("每秒畫格數   1–30"),opt.Fps);
        var width=Number(L.T("輸出寬度上限   0 原尺寸"),opt.Width);
        var countdown=Number(L.T("精準錄製倒數   0–10 秒"),opt.Countdown);
        var seconds=Number(L.T("自動停止秒數   0 手動，最多 1 小時"),opt.Seconds);
        var limit=Number(L.T("檔案上限 MB   0 不限，接近時停止"),opt.Limit);
        var loops=Number(L.T("播放次數   0 無限循環"),opt.Loops);
        var palette=Toggle(L.T("精簡色盤（128 色）"),opt.Lite);
        var cursor=Toggle(L.T("錄入系統游標"),opt.Cursor);
        var mouse=Toggle(L.T("記住區域內的游標位置與點擊，供剪輯加效果"),opt.Effects);
        if(!start) body.Children.Add(UI.Text(L.T("快速錄製與原地重錄會直接開始，只有精準錄製使用倒數。"),12,UI.Muted));
        foreach(var choice in new[]{cursor,mouse}) { advanced.Children.Remove(choice); body.Children.Add(choice); }
        var more=new Expander { Header=UI.Text(L.T("進階設定  ·  尺寸、倒數、循環與上限"),13,UI.Ink,true),Content=advanced,Margin=new Thickness(0,8,0,5) };
        more.Expanded+=(_,_)=>Height=Math.Min(610,SystemParameters.WorkArea.Height);
        body.Children.Add(more);
        void Preview()
        {
            string px=width.Text=="0"?L.T("原尺寸"):L.T("最寬 ")+width.Text+" px";
            presetInfo.Text=L.F("{0} FPS　·　{1}　·　{2} 色　·　精準倒數 {3} 秒", fps.Text, px, (palette.IsChecked==true?128:256), countdown.Text);
        }
        countdown.TextChanged+=(_,_)=>Preview();
        void Preset(string title,int rate,int size,bool lite)
        {
            var key=UI.Btn(title,()=> { fps.Text=rate.ToString(); width.Text=size.ToString(); palette.IsChecked=lite; });
            void Sync(){ Preview(); UI.SetPrimary(key,fps.Text==rate.ToString() && width.Text==size.ToString() && palette.IsChecked==lite); }
            fps.TextChanged+=(_,_)=>Sync(); width.TextChanged+=(_,_)=>Sync();
            palette.Checked+=(_,_)=>Sync(); palette.Unchecked+=(_,_)=>Sync(); Sync(); presets.Children.Add(key);
        }
        Preset(L.T("輕量"),6,640,true); Preset(L.T("標準"),10,960,false); Preset(L.T("流暢"),15,1280,false);
        int Read(TextBox field,int min,int max)
        {
            if (int.TryParse(field.Text,out var n) && n>=min && n<=max) return n;
            more.IsExpanded=true; field.Focus(); field.SelectAll(); throw new ArgumentException(L.F("請輸入 {0} 到 {1} 之間的整數。", min, max));
        }
        foot.Children.Add(UI.Btn(L.T("取消"),Close));
        foot.Children.Add(UI.Btn(start ? L.T("開始錄製") : L.T("確定"),()=>
        {
            opt.Fps=Read(fps,1,30); opt.Width=Read(width,0,8192); opt.Countdown=Read(countdown,0,10);
            opt.Seconds=Read(seconds,0,3600); opt.Limit=Read(limit,0,2048); opt.Loops=Read(loops,0,999);
            opt.Lite=palette.IsChecked==true; opt.Cursor=cursor.IsChecked==true; opt.Effects=mouse.IsChecked==true;
            save(); DialogResult=true;
        },true));
    }
}

// Four small, click-through strips avoid allocating an overlay the size of the desktop.
internal sealed class CaptureOutline : IDisposable
{
    sealed class Strip : F.Form
    {
        protected override bool ShowWithoutActivation => true;
        protected override F.CreateParams CreateParams
        {
            get { var cp=base.CreateParams; cp.ExStyle |= 0x080800A0; return cp; }
        }
        protected override void WndProc(ref F.Message m)
        {
            if (m.Msg==0x84) { m.Result=new IntPtr(-1); return; }
            base.WndProc(ref m);
        }
    }
    readonly List<Strip> sides=[];
    internal CaptureOutline(Rectangle r)
    {
        const int d=3;
        var bounds=F.SystemInformation.VirtualScreen;
        void Side(Rectangle outer,Rectangle inner)
        {
            var rect=bounds.Contains(outer)?outer:inner;
            var f=new Strip { AutoScaleMode=F.AutoScaleMode.None, FormBorderStyle=F.FormBorderStyle.None,
                ShowInTaskbar=false, TopMost=true, StartPosition=F.FormStartPosition.Manual, Bounds=rect,
                BackColor=Color.Gold, Opacity=.94 };
            sides.Add(f);
            bool excluded=Desktop.SetWindowDisplayAffinity(f.Handle,0x11);
            if (!excluded && rect.IntersectsWith(r)) return;
            f.Show(); Desktop.SetWindowPos(f.Handle,new IntPtr(-1),rect.X,rect.Y,rect.Width,rect.Height,0x10);
        }
        try
        {
            Side(new(r.Left,r.Top-d,r.Width,d),new(r.Left,r.Top,r.Width,d));
            Side(new(r.Left,r.Bottom,r.Width,d),new(r.Left,r.Bottom-d,r.Width,d));
            Side(new(r.Left-d,r.Top,d,r.Height),new(r.Left,r.Top,d,r.Height));
            Side(new(r.Right,r.Top,d,r.Height),new(r.Right-d,r.Top,d,r.Height));
        }
        catch { Dispose(); throw; }
    }
    internal Rectangle[] Bounds=>sides.Where(s=>s.Visible).Select(s=>s.Bounds).ToArray();
    public void Paint(Color c) { foreach(var f in sides) f.BackColor=c; }
    public void Dispose() { foreach(var f in sides) f.Dispose(); }
}

internal record MouseSample(int Time,int X,int Y,int Button);
internal sealed class RecordingState
{
    public volatile bool Paused;
    internal MonitorBar? Bar;
    internal void Stop() => Bar?.Finish(true);
    public readonly List<MouseSample> Points=[];
    public long Bytes;
    public bool Limited;
    internal bool WantCover;
    internal long Elapsed;
    internal System.Windows.Media.Imaging.BitmapSource? Cover;
    internal FileStream? Recovery;
    internal void Preserve(string path)
    {
        if(Bytes==0 || Bytes>64*1024*1024)return;
        try
        {
            using var file=File.OpenRead(path);
            var temp=new FileStream(Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".tmp"),FileMode.CreateNew,
                FileAccess.ReadWrite,FileShare.None,65536,FileOptions.DeleteOnClose);
            try {file.CopyTo(temp);temp.Position=0;Recovery=temp;}
            catch {temp.Dispose();throw;}
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) { System.Diagnostics.Debug.WriteLine(ex); }
    }
}
