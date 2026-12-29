using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Microsoft.Win32;
using System.Threading;
using System.Windows.Media;
using System.Windows.Shapes;
using static PixelGrab.GifPlayer;
using Path=System.IO.Path;
using Cel=PixelGrab.Movie.Cel;

namespace PixelGrab;

internal sealed class GifEditor : Window
{
    internal void ShowForInput()
    {
        player.Stage.Focusable=true;
        UI.OpenForInput(this,player.Stage);
    }
    readonly Movie movie;
    readonly GifPlayer player;
    readonly Preferences prefs;
    readonly Storage store;
    readonly Action<string> saved;
    readonly TextBlock summary=UI.Text("",13,UI.Accent,true);
    readonly TextBlock info=UI.Text("",13,UI.Muted);
    readonly Canvas track=new() { Background=Brushes.Transparent,Cursor=Cursors.Cross,Height=62 };
    readonly UniformGrid strip=new() { Rows=1,Columns=10,IsHitTestVisible=false };
    readonly StackPanel layers=new();
    readonly TextBox hold=new() { Text="0.5",Width=50,VerticalAlignment=VerticalAlignment.Center,ToolTip=L.T("停留秒數") };
    readonly WrapPanel tools=new(),operations=new();
    readonly Rectangle zoom=new() { Stroke=Brushes.Gold,StrokeThickness=2,IsHitTestVisible=false };
    readonly Canvas guide=new() { IsHitTestVisible=false };
    readonly Button export;
    readonly string input;
    Movie.Plan clean;
    CancellationTokenSource? saving,filmWork;
    int a,b,anchor,drag=-1;
    bool selectingZoom;
    Point? zoomStart;
    public GifEditor(Entry item,Preferences p,Storage storage,Action<string> done)
    {
        input=item.Value; prefs=p; store=storage; saved=done;
        movie=new Movie(input,item.Pointer); clean=movie.State; b=movie.Count-1;
        UI.Surface(this,L.T("PixelGrab    /    編輯動圖"),Math.Min(1060,SystemParameters.WorkArea.Width),Math.Min(795,SystemParameters.WorkArea.Height));
        MinWidth=795; MinHeight=570;
        var root=new DockPanel { Margin=new Thickness(12,8,12,10) };
        Content=root;
        UI.Dock(root,tools,Dock.Top);
        var extra=new WrapPanel { Visibility=Visibility.Collapsed,Margin=new Thickness(0,2,0,5) };
        UI.Dock(root,extra,Dock.Top);
        var footer=new DockPanel { Margin=new Thickness(0,7,0,0) };
        export=UI.Btn(L.T("匯出 GIF"),Export,true);
        UI.Dock(footer,export,Dock.Right);
        UI.Dock(footer,Key(L.T("關閉"),Close),Dock.Right);
        UI.Dock(root,footer,Dock.Bottom);
        UI.Dock(footer,operations,Dock.Left);
        info.TextWrapping=TextWrapping.NoWrap; info.TextTrimming=TextTrimming.CharacterEllipsis;
        info.SetBinding(ToolTipProperty,new System.Windows.Data.Binding("Text"){ Source=info });
        footer.Children.Add(info.Space(12,0,0,0));
        UI.Dock(root,new ScrollViewer { Content=layers,MaxHeight=84,VerticalScrollBarVisibility=ScrollBarVisibility.Auto },Dock.Bottom);
        var film=new Grid { Height=62,Margin=new Thickness(0,3,0,5),Background=UI.Brush("#243639") };
        film.Children.Add(strip); film.Children.Add(track); UI.Dock(root,film,Dock.Bottom);
        var line=new DockPanel();
        var precise=new StackPanel {Orientation=Orientation.Horizontal,Visibility=Visibility.Collapsed};
        UI.Dock(line,precise,Dock.Left);
        precise.Children.Add(Key(L.T("A 起點"),()=>Range(player!.Index,Math.Max(player.Index,b))));
        precise.Children.Add(Key(L.T("B 終點"),()=>Range(Math.Min(a,player!.Index),player.Index)));
        UI.Dock(line,Key(L.T("整段"),()=>Range(0,movie.Count-1)),Dock.Left);
        precise.Children.Add(Key(L.T("目前格"),()=>Range(player!.Index,player.Index)));
        var hint=UI.Text(L.T("拖曳選取　·　雙擊選片段"),12,UI.Muted);
        UI.Dock(line,hint.Space(4,0,4,0),Dock.Right);
        line.SizeChanged+=(_,_)=>hint.Visibility=line.ActualWidth<810?Visibility.Collapsed:Visibility.Visible;
        line.Children.Add(summary.Space(8,0,0,0)); UI.Dock(root,line,Dock.Bottom);
        player=new GifPlayer(movie);
        root.Children.Add(player);
        player.Stage.Children.Add(guide); guide.Children.Add(zoom);
        player.PositionChanged+=Paint;
        track.SizeChanged+=(_,_)=>Paint();
        track.ToolTip=L.T("拖曳選一段，拖動金色端點微調。雙擊選取分割片段，按住 Shift 拖動選取內容可重新排序。");
        track.MouseLeftButtonDown+=(_,e)=>
        {
            player.Pause();
            double x=e.GetPosition(track).X;
            int i=IndexOf(x);
            if(e.ClickCount==2)
            {
                int l=i,r=i;
                while(l>0 && !movie.State.Cells[l].Cut) l--;
                while(r+1<movie.Count && !movie.State.Cells[r+1].Cut) r++;
                Range(l,r); player.Seek(l); return;
            }
            double left=Math.Abs(x-X(a)),right=Math.Abs(x-X(b+1));
            drag=Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)?3:Math.Min(left,right)<10?(left<=right?0:1):2;
            anchor=i; track.CaptureMouse();
            if(drag==2) Range(i,i);
            player.Seek(i);
        };
        track.MouseMove+=(_,e)=>
        {
            if(!track.IsMouseCaptured || drag<0)
            {
                double at=e.GetPosition(track).X;
                track.Cursor=Math.Min(Math.Abs(at-X(a)),Math.Abs(at-X(b+1)))<10?Cursors.SizeWE:Cursors.Cross;
                return;
            }
            int i=IndexOf(e.GetPosition(track).X);
            if(drag==0) Range(Math.Min(b,i),b);
            if(drag==1) Range(a,Math.Max(a,i));
            if(drag==2) Range(Math.Min(anchor,i),Math.Max(anchor,i));
        };
        track.LostMouseCapture+=(_,_)=>drag=-1;
        track.MouseLeftButtonUp+=(_,e)=>
        {
            int i=IndexOf(e.GetPosition(track).X);
            int action=drag;
            track.ReleaseMouseCapture();
            if(action==3) Move(i>=b?i+1:i);
            else if(action>=0) player.Seek(action==0?a:action==1?b:i);
            drag=-1;
        };
        void Top(string text,Action run,string? tip=null)=>extra.Children.Add(
            L.Source(text) is "游標" or "聚光" or "點擊" ? Key(text,()=>{player.Pause(); run();},tip) :
            EditorIcons.Compact(text,()=>{player.Pause(); run();},tip??text,true));
        void Icon(string name,Action action)
        {
            tools.Children.Add(EditorIcons.Compact(name,action,name+(name==L.T("復原")?"  Ctrl+Z":"  Ctrl+Y")));
        }
        void Gap(Panel panel) => panel.Children.Add(new Border {Background=UI.Brush("#728582"),Width=1,Margin=new Thickness(6,6,6,6)});
        Icon(L.T("復原"),()=>History(false)); Icon(L.T("重做"),()=>History(true));
        Gap(tools);
        Top(L.T("插入檔案"),Insert,L.T("在目前格後加入 GIF 或靜態圖片"));
        tools.Children.Add(EditorIcons.Compact(L.T("文字"),()=>{player.Pause(); Annotate(true);},L.T("在選取的時間內加入文字"),true));
        tools.Children.Add(EditorIcons.Compact(L.T("標註與裁切"),()=>{player.Pause(); Annotate();},L.T("套用到 A–B。裁切、縮放和旋轉請先選整段。"),true));
        var more=Key(L.T("更多工具 ▾"),()=>{},L.T("插入、放大、單格擷取、片段順序、速度和停留秒數"));
        tools.Children.Add(more);
        more.Click+=(_,_)=>{
            bool open=extra.Visibility!=Visibility.Visible;
            extra.Visibility=precise.Visibility=open?Visibility.Visible:Visibility.Collapsed;
            hint.Text=open?L.T("拖曳選取　·　Shift 拖移片段"):L.T("拖曳選取　·　雙擊選片段");
            more.Content=open?L.T("收合工具 ▴"):L.T("更多工具 ▾");
            if(!open) EndZoom();
        };
        Top(L.T("局部放大"),()=> { selectingZoom=true; player.Stage.Cursor=Cursors.Cross; info.Text=L.T("拖曳框選放大範圍，Esc 取消"); });
        Top(L.T("擷取單格"),()=>
        {
            var menu=new ContextMenu();
            void Add(string title,Action action)
            {
                var choice=new MenuItem {Header=title}; choice.Click+=(_,_)=>Try(action);
                menu.Items.Add(choice);
            }
            Add(L.T("複製目前畫格"),player.CopyFrame);
            Add(L.T("加到圖片歷史"),()=>{using var frame=movie.Render(player.Index);store.AddVersion(frame);info.Text=L.T("這一格已加入圖片歷史。");});
            Add(L.T("另存單格"),()=>{using var frame=movie.Render(player.Index);if(UI.Save(frame,prefs) is string path) {info.Text=L.T("已另存單格"); UI.OpenLink(info,path);}});
            Add(L.T("用圖片編輯器開啟"),()=>new Editor(movie.Render(player.Index),prefs,store:store,unretained:true).Show());
            menu.IsOpen=true;
        });
        if(item.Pointer?.Length>0)
        {
            Top(L.T("游標"),()=>Effects(0)); Top(L.T("聚光"),()=>Effects(1)); Top(L.T("點擊"),()=>Effects(2));
        }
        void Op(string text,Action run)=>(L.Source(text) is "保留選取" or "刪除選取" or "分割"?operations:extra).Children.Add(EditorIcons.Compact(text,()=> { player.Pause(); run(); },L.Source(text) switch
        {
            "保留選取"=>L.T("只保留 A–B，移除前後片段"),
            "刪除選取"=>L.T("刪除 A–B，保留前後片段  Delete"),
            "分割"=>L.T("從播放位置分割，雙擊時間軸選取片段"),
            "來回"=>L.T("正放後倒放選取的片段"),
            "倒轉"=>L.T("反轉選取片段的順序"),
            _=>text
        },L.Source(text) is "保留選取" or "刪除選取" or "分割"));
        Op(L.T("保留選取"),()=>Replace(0,movie.Count-1,Slice()));
        Op(L.T("刪除選取"),()=>Replace(a,b,[]));
        Gap(operations);
        Op(L.T("分割"),()=> { var i=player.Index; Replace(i,i,[movie.State.Cells[i] with { Cut=true }]); Range(i,movie.Count-1); });
        Gap(extra);
        Op(L.T("複製片段"),()=>Replace(b+1,b,Slice()));
        Op(L.T("移到開頭"),()=>Move(0)); Op(L.T("移到結尾"),()=>Move(movie.Count));
        Gap(extra);
        Op(L.T("倒轉"),()=>Replace(a,b,Slice().Reverse()));
        Op(L.T("來回"),()=>Replace(a,b,Slice().Concat(Slice().Reverse().Skip(1).Take(Math.Max(0,b-a-1)))));
        Gap(extra);
        var speed=EditorIcons.Compact(L.T("調速"),()=>{},L.T("直接調整選取片段的速度，可復原"),true);
        extra.Children.Add(speed);
        speed.Click+=(_,_)=>{
            player.Pause();
            var menu=new ContextMenu {PlacementTarget=speed,Placement=PlacementMode.Bottom};
            foreach(double factor in new[]{.25,.5,.75,1.25,1.5,2,4})
            {
                var itemSpeed=new MenuItem { Header=$"{factor}×   ·   "+(factor<1?L.T("慢放"):L.T("加速")) };
                itemSpeed.Click+=(_,_)=>Try(()=>Replace(a,b,Slice().Select(f=>f with {
                    Delay=Compat.Clamp((int)Math.Round(f.Delay/factor),20,650000) })));
                menu.Items.Add(itemSpeed);
            }
            menu.IsOpen=true;
        };
        var clock=EditorIcons.Compact(L.T("停留秒數"),()=>{},L.T("設定目前畫格停留多久"));
        extra.Children.Add(clock);
        var popup=new Popup {PlacementTarget=clock,Placement=PlacementMode.Bottom,StaysOpen=false};
        var row=new StackPanel {Orientation=Orientation.Horizontal,Margin=new Thickness(8)};
        row.Children.Add(UI.Text(L.T("目前格停留 "),13)); row.Children.Add(hold); row.Children.Add(UI.Text(L.T(" 秒  "),13));
        void ApplyHold()
        {
            if(!double.TryParse(hold.Text,out double seconds) || !(seconds>=.02 && seconds<=600))
                throw new ArgumentException(L.T("請輸入 0.02 至 600 秒。"));
            popup.IsOpen=false;
            int i=player.Index; Replace(i,i,[movie.State.Cells[i] with { Delay=(int)Math.Round(seconds*1000) }]);
        }
        row.Children.Add(Key(L.T("套用"),ApplyHold));
        var frame=new Border{Child=row,BorderThickness=new Thickness(2)};
        frame.SetResourceReference(Border.BackgroundProperty,"Paper");
        frame.SetResourceReference(Border.BorderBrushProperty,"Line");
        popup.Child=frame;
        hold.KeyDown+=(_,e)=> {
            if(e.Key==System.Windows.Input.Key.Enter) {e.Handled=true;Try(ApplyHold);}
            else if(e.Key==System.Windows.Input.Key.Escape) {e.Handled=true;popup.IsOpen=false;}
        };
        clock.Click+=(_,_)=> {
            player.Pause(); hold.Text=(movie.State.Cells[player.Index].Delay/1000d).ToString("0.###");
            popup.IsOpen=true; hold.Focus(); hold.SelectAll();
        };
        BuildZoom();
        AllowDrop=true;
        Drop+=(_,e)=> { if(saving==null && e.Data.GetData(DataFormats.FileDrop) is string[] paths && paths.Length>0) Try(()=>Import(paths[0])); };
        PreviewKeyDown+=(_,e)=>
        {
            if(saving!=null || Keyboard.FocusedElement is TextBox) return;
            if(e.Key==System.Windows.Input.Key.Escape) { EndZoom(); player.Stage.ReleaseMouseCapture(); }
            else if(e.Key==System.Windows.Input.Key.Space) player.Toggle();
            else if(e.Key==System.Windows.Input.Key.Left || e.Key==System.Windows.Input.Key.Right) player.Seek(player.Index+(e.Key==System.Windows.Input.Key.Left?-1:1));
            else if(e.Key==System.Windows.Input.Key.Delete) Try(()=>Replace(a,b,[]));
            else if(Keyboard.Modifiers==ModifierKeys.Control && e.Key is System.Windows.Input.Key.Z or System.Windows.Input.Key.Y) History(e.Key==System.Windows.Input.Key.Y);
            else return;
            e.Handled=true;
        };
        Closing+=(_,e)=>
        {
            if(saving!=null) { e.Cancel=true; saving.Cancel(); return; }
            if(clean!=movie.State && MessageBox.Show(this,L.T("修改尚未匯出，確定捨棄？"),L.T("編輯動圖"),MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes) e.Cancel=true;
        };
        Closed+=(_,_)=> { filmWork?.Cancel(); player.Dispose(); movie.Dispose(); };
        Refresh(0);
    }
    void Try(Action task){try{task();}catch(Exception ex){UI.Error(ex.Message);}}
    IEnumerable<Cel> Slice()=>movie.State.Cells.Skip(a).Take(b-a+1);
    void Range(int from,int to){ a=from; b=to; Paint(); }
    void Replace(int first,int last,IEnumerable<Cel> chunk)
    {
        var data=chunk.ToArray(); movie.Replace(first,last,data);
        a=Math.Min(first,movie.Count-1); b=Math.Max(a,first+data.Length-1);
        Refresh(a);
    }
    void Move(int to)
    {
        int length=b-a;
        movie.Move(a,b,to);
        if(to<a || to>b+1) { a=to>b?to-length-1:to; b=a+length; }
        Refresh(a);
    }
    void Effects(int key)
    {
        var s=movie.State;
        movie.Change(key switch { 0=>s with {Pointer=!s.Pointer},1=>s with {Highlight=!s.Highlight},_=>s with {Clicks=!s.Clicks} });
        Refresh(player.Index);
    }
    void History(bool forward){movie.History(forward); a=0; b=movie.Count-1; Refresh(player.Index);}
    int IndexOf(double x)=>movie.At((int)(Math.Max(0,x)*movie.Starts[movie.Count]/Math.Max(1,track.ActualWidth)));
    double X(int index)=>movie.Starts[index]*track.ActualWidth/movie.Starts[movie.Count];
    readonly Rectangle playhead=new() { Width=3,Height=62,Fill=Brushes.White,IsHitTestVisible=false };
    (int,int,double,Movie.Plan?) painted;
    void Paint()
    {
        summary.Text=L.F("第 {0} / {1} 格    A–B   {2} – {3}", player.Index+1, movie.Count, Stamp(movie.Starts[a]), Stamp(movie.Starts[b+1]));
        Canvas.SetLeft(playhead,X(player.Index));
        if(painted==(a,b,track.ActualWidth,movie.State)) return;
        painted=(a,b,track.ActualWidth,movie.State);
        track.Children.Clear();
        void Box(double left,double width,Brush brush,double height=62)
        {
            var shape=new Rectangle {Width=Math.Max(0,width),Height=height,Fill=brush,IsHitTestVisible=false};
            Canvas.SetLeft(shape,Math.Max(0,left)); track.Children.Add(shape);
        }
        var dim=UI.Brush("#AB111B22");
        Box(0,X(a),dim); Box(X(b+1),track.ActualWidth-X(b+1),dim);
        Box(X(a),X(b+1)-X(a),Brushes.Gold,3);
        Box(X(a),5,Brushes.Gold); Box(X(b+1)-5,5,Brushes.Gold);
        foreach(var i in cuts) Box(X(i),2,Brushes.OrangeRed);
        track.Children.Add(playhead);
    }
    int[] cuts=[];
    void Refresh(int index)
    {
        EndZoom(); player.Pause();
        cuts=Enumerable.Range(0,movie.Count).Where(i=>movie.State.Cells[i].Cut).Take(200).ToArray();
        var s=movie.State;
        info.Text=L.F("{0} × {1}   ·   {2}   ·   {3} 格  ", s.Size.Width, s.Size.Height, Stamp(movie.Duration), movie.Count)+(s.Pointer?L.T(" 游標"):"")+(s.Highlight?L.T(" 聚光"):"")+(s.Clicks?L.T(" 點擊"):"");
        player.Seek(index);
        Film();
        RebuildLayers();
    }
    async void Film()
    {
        filmWork?.Cancel();
        using var work=new CancellationTokenSource();
        filmWork=work;
        var token=work.Token;
        strip.Children.Clear();
        int n=Math.Min(10,movie.Count);
        strip.Columns=n;
        var tiles=Enumerable.Range(0,n).Select(_=>new Image {Stretch=Stretch.UniformToFill,ClipToBounds=true,Margin=new Thickness(1)}).ToArray();
        foreach(var image in tiles)strip.Children.Add(image);
        using var snapshot=movie.Snapshot();
        var progress=new Progress<(int i,ImageSource picture)>(pair=> {if(!token.IsCancellationRequested)tiles[pair.i].Source=pair.picture;});
        try
        {
            void Generate(IProgress<(int,ImageSource)> update)
            {
                for(int i=0;i<n;i++)
                {
                    if(token.IsCancellationRequested)return;
                    int pos=snapshot.At((int)((long)snapshot.Starts[snapshot.Count]*i/n));
                    using var frame=snapshot.Render(pos);
                    double k=Math.Min(110.0/frame.Width,64.0/frame.Height);
                    using var small=new D.Bitmap(frame,Math.Max(1,(int)(frame.Width*k)),Math.Max(1,(int)(frame.Height*k)));
                    update.Report((i,Images.Source(small)));
                }
            }
            await Task.Run(()=>Generate(progress));
        }
        catch(Exception ex){if(!token.IsCancellationRequested)info.Text=ex.Message;}
        finally { if(filmWork==work)filmWork=null; }
    }
    void RebuildLayers()
    {
        layers.Children.Clear();
        var cells=movie.State.Cells;
        foreach(var layer in cells.SelectMany(f=>f.Layers).Distinct().Where(l=>!l.Recipe.OfType<EditorDocument.Transform>().Any()))
        {
            int first=Array.FindIndex(cells,c=>c.Layers.Contains(layer)),last=Array.FindLastIndex(cells,c=>c.Layers.Contains(layer));
            var row=new DockPanel();
            UI.Dock(row,Key(layer.Name,()=> {Range(first,last); player.Seek(first);}),Dock.Left);
            UI.Dock(row,Key(L.T("移除"),()=> {movie.LayerRange(layer,-1,-1);Refresh(player.Index);}),Dock.Right);
            UI.Dock(row,Key(L.T("套用 A–B"),()=> {movie.LayerRange(layer,a,b);Refresh(player.Index);}),Dock.Right);
            var lane=new Canvas { Background=UI.Brush("#35484B"),Height=21,ClipToBounds=true };
            var block=new Border { Background=UI.Skin.Primary,Cursor=Cursors.SizeAll,Height=21,
                Child=UI.Text("  ↔  "+layer.Name,12,UI.Skin.OnPrimary,true) };
            lane.Children.Add(block); row.Children.Add(lane); layers.Children.Add(row);
            void Place(int l,int r)
            {
                double k=lane.ActualWidth/movie.Duration;
                Canvas.SetLeft(block,movie.Starts[l]*k); block.Width=Math.Max(5,(movie.Starts[r+1]-movie.Starts[l])*k);
            }
            lane.SizeChanged+=(_,_)=>Place(first,last);
            int start=0,edge=0,left=first,right=last;
            int Hit(MouseEventArgs e)=>movie.At((int)(e.GetPosition(lane).X*movie.Duration/Math.Max(1,lane.ActualWidth)));
            block.MouseLeftButtonDown+=(_,e)=>
            {
                player.Pause(); start=Hit(e); double x=e.GetPosition(block).X;
                edge=x<7?-1:x>block.ActualWidth-7?1:0; block.CaptureMouse();
            };
            block.MouseMove+=(_,e)=>
            {
                if(!block.IsMouseCaptured)return;
                int now=Hit(e);
                if(edge<0) left=Math.Min(now,right);
                else if(edge>0) right=Math.Max(now,left);
                else {left=Compat.Clamp(first+now-start,0,movie.Count-1-(last-first));right=left+last-first;}
                Place(left,right);
            };
            block.MouseLeftButtonUp+=(_,_)=> {block.ReleaseMouseCapture(); movie.LayerRange(layer,left,right); Refresh(player.Index);};
        }
    }
    void Annotate(bool text=false)
    {
        if(player.Index<a || player.Index>b) player.Seek(a);
        Editor? editor=null;
        editor=new Editor(movie.Render(player.Index),prefs,_=>
        {
            movie.ApplyRecipe(editor!.Document.Recipe,a,b); Refresh(player.Index); return true;
        },store:store,reviewOnly:true) { Owner=this,Title=L.T("GIF    /    標註 A–B　·　裁切與旋轉請先選整段") };
        if(text)editor.Select(Tool.Text);
        editor.ShowDialog();
    }
    void EndZoom(){selectingZoom=false; zoomStart=null; zoom.Visibility=Visibility.Collapsed; player.Stage.Cursor=Cursors.Arrow; }
    void BuildZoom()
    {
        var stage=player.Stage;
        stage.MouseLeftButtonDown+=(_,e)=>{if(!selectingZoom)return; zoomStart=e.GetPosition(stage); stage.CaptureMouse();};
        stage.MouseMove+=(_,e)=>
        {
            if(zoomStart is not Point start)return;
            var box=new Rect(start,e.GetPosition(stage)); Canvas.SetLeft(zoom,box.X);Canvas.SetTop(zoom,box.Y);
            zoom.Width=box.Width;zoom.Height=box.Height;zoom.Visibility=Visibility.Visible;
        };
        stage.MouseLeftButtonUp+=(_,e)=>
        {
            stage.ReleaseMouseCapture();
            if(zoomStart is not Point start)return;
            EndZoom();
            var size=movie.State.Size;
            double k=Math.Min(stage.ActualWidth/size.Width,stage.ActualHeight/size.Height);
            var box=new Rect(start,e.GetPosition(stage));
            var r=new D.Rectangle((int)((box.X-(stage.ActualWidth-size.Width*k)/2)/k),(int)((box.Y-(stage.ActualHeight-size.Height*k)/2)/k),(int)(box.Width/k),(int)(box.Height/k));
            r.Intersect(new D.Rectangle(D.Point.Empty,size)); if(r.Width<2 || r.Height<2)return;
            movie.LayerRange(new(L.T("局部放大"),[],r),a,b); Refresh(player.Index);
        };
    }
    void Insert()
    {
        var pick=new OpenFileDialog {Filter=L.T("動圖或圖片|*.gif;*.png;*.jpg;*.jpeg;*.bmp")};
        if(pick.ShowDialog(this)==true) Import(pick.FileName);
    }
    void Import(string file)
    {
        int at=player.Index+1,old=movie.Count;
        movie.Import(file,at); a=at;b=a+movie.Count-old-1; Refresh(a);
    }
    async void Export()
    {
        if(saving!=null){ saving.Cancel(); return; }
        player.Pause();
        var options=new GifExportDialog(movie);
        options.Owner=this;
        if(options.ShowDialog()!=true)return;
        var dialog=new SaveFileDialog { Filter=L.T("GIF 動圖|*.gif"), FileName=Path.GetFileNameWithoutExtension(input)+L.T("-編輯.gif"),InitialDirectory=Path.GetDirectoryName(input) };
        if(dialog.ShowDialog(this)!=true)return;
        if(movie.State.Cells.Any(c=>string.Equals(c.File,dialog.FileName,StringComparison.OrdinalIgnoreCase)))
        { UI.Error(L.T("請指定新檔名，避免覆蓋剪輯來源。"));return; }
        string tmp=dialog.FileName+"."+Guid.NewGuid()+".tmp";
        saving=new CancellationTokenSource();
        var token=saving.Token;
        var progress=new Progress<int>(n=>{if(saving!=null)info.Text=L.F("正在編碼   {0}%", n);});
        export.Content=L.T("取消匯出");
        var root=(DockPanel)Content;
        var disabled=root.Children.OfType<UIElement>().Where(c=>c!=export.Parent).ToList();
        disabled.ForEach(c=>c.IsEnabled=false);
        try
        {
            var result=await Task.Run(()=>
            {
                using var output=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None);
                return movie.Export(output,options.Result!,token,progress);
            });
            token.ThrowIfCancellationRequested();
            Compat.Move(tmp,dialog.FileName);
            clean=movie.State;
            info.Text=L.F("已匯出   {0} px   ·   {1} 格   ·   {2:0.000} MB", result.Width, result.Frames, result.Bytes/1000000.0);
            UI.OpenLink(info,dialog.FileName);
            saved(dialog.FileName);
        }
        catch(OperationCanceledException){info.Text=L.T("已取消，編輯內容仍在。");}
        catch(Exception ex){UI.Error(ex.Message);}
        finally
        {
            saving.Dispose();saving=null; disabled.ForEach(c=>c.IsEnabled=true);export.Content=L.T("匯出 GIF");
            if(File.Exists(tmp)) File.Delete(tmp);
        }
    }
}

internal sealed class GifExportDialog : Window
{
    public Movie.ExportOptions? Result { get;private set; }
    public GifExportDialog(Movie movie)
    {
        UI.Surface(this,L.T("PixelGrab    /    匯出 GIF"),465,485);
        MinWidth=438;MinHeight=475;
        var body=new StackPanel { Margin=new Thickness(18,10,18,8) }; Content=body;
        body.Children.Add(UI.Text(L.F("{0} × {1}    ·    {2}    ·    {3} 格", movie.State.Size.Width, movie.State.Size.Height, Stamp(movie.Duration), movie.Count),16,UI.Ink,true));
        var choices=new UniformGrid { Columns=3,Margin=new Thickness(0,8,0,8) }; body.Children.Add(choices);
        TextBox Field(string name,int n)
        {
            var row=new DockPanel {Margin=new Thickness(0,3,0,3)};
            var input=new TextBox {Text=n.ToString(),Width=90}; UI.Dock(row,input,Dock.Right);
            row.Children.Add(UI.Text(name,14));body.Children.Add(row);return input;
        }
        var width=Field(L.T("輸出寬度 px（等比例）"),movie.State.Size.Width);
        var fps=Field(L.T("FPS 上限（0 維持原始時間）"),0);
        var loops=Field(L.T("播放次數（0 無限循環）"),movie.Loops);
        var limit=Field(L.T("容量上限 MB（0 不限）"),0);
        var shortcuts=new WrapPanel();
        foreach(int amount in new[]{1,2,5,10,0})
            shortcuts.Children.Add(Key(amount==0?L.T("不限"):amount+" MB",()=>limit.Text=amount.ToString()));
        body.Children.Add(shortcuts);
        var lite=new CheckBox {Content=L.T("使用精簡色盤"),Margin=new Thickness(0,5,0,5)}; body.Children.Add(lite);
        void Option(string label,int w,int rate,bool reduced)
        {
            choices.Children.Add(Key(label,()=> {width.Text=Math.Min(movie.State.Size.Width,w).ToString();fps.Text=rate.ToString();lite.IsChecked=reduced;}));
        }
        Option(L.T("原尺寸"),16384,0,false);Option(L.T("平衡"),960,10,false);Option(L.T("輕量"),640,6,true);
        body.Children.Add(UI.Text(L.T("設定上限後會視需要縮小尺寸、精簡色盤及降低幀率。匯出前會驗證容量。透明區域以白色合成。"),12,UI.Muted));
        int Read(TextBox field,int min,int max)
        {
            if(int.TryParse(field.Text,out int n) && n>=min && n<=max) return n;
            field.Focus(); throw new ArgumentException(L.F("請輸入 {0} 至 {1} 的整數。", min, max));
        }
        Movie.ExportOptions ReadOptions()=>new(Read(width,1,16384),Read(fps,0,50),Read(loops,0,65536),Read(limit,0,4096)*1000000L,lite.IsChecked==true);
        var estimate=UI.Text(L.T("可先試算輸出容量，不會修改原檔。"),12,UI.Accent);
        estimate.Margin=new Thickness(2,4,2,3);body.Children.Add(estimate);
        var commands=new StackPanel { Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right };
        var save=UI.Btn(L.T("選擇儲存位置"),()=> {Result=ReadOptions();DialogResult=true;},true);
        CancellationTokenSource? estimating=null;
        Closed+=(_,_)=>estimating?.Cancel();
        var test=UI.Btn(L.T("試算容量"),()=>{});
        test.Click+=async (_,_) =>
        {
            if(estimating!=null){ estimating.Cancel();return; }
            try
            {
                var current=ReadOptions();
                estimating=new CancellationTokenSource();
                var token=estimating.Token;
                test.Content=L.T("停止試算"); save.IsEnabled=false;
                estimate.Text=L.T("正在試算，會使用暫存空間…");
                using var copy=movie.Snapshot();
                var result=await Task.Run(()=>
                {
                    using var tmp=new FileStream(Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".tmp"),FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,4096,FileOptions.DeleteOnClose);
                    return copy.Export(tmp,current,token);
                });
                estimate.Text=ReadOptions()==current?L.F("預估 {0:0.000} MB   ·   {1} px   ·   {2} 格", result.Bytes/1000000.0, result.Width, result.Frames):L.T("設定已變更，請重新試算。");
            }
            catch(OperationCanceledException) {estimate.Text=L.T("已停止試算。");}
            catch(Exception ex){estimate.Text=ex.Message;}
            finally{estimating?.Dispose();estimating=null;test.Content=L.T("試算容量");save.IsEnabled=true;}
        };
        foreach(var field in new[]{width,fps,loops,limit})field.TextChanged+=(_,_)=>estimate.Text=L.T("設定已變更，可重新試算。");
        lite.Click+=(_,_)=>estimate.Text=L.T("設定已變更，可重新試算。");
        commands.Children.Add(test); commands.Children.Add(save); body.Children.Add(commands);
    }
}
