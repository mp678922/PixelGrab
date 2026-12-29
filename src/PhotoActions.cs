using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PixelGrab;

internal sealed partial class ShelfPanel
{
    readonly Button compare;
    internal readonly List<int> Picks=[];
    internal bool Multiple=>Picks.Count>1;
    internal void TogglePick(int index)
    {
        EndPeek();
        if(files?[index].Kind!=Kind.Photo)return;
        if(files[Selected].Kind!=Kind.Photo || !Multiple && index==Selected)
        {
            SelectPhoto(index);SetNote(L.T("Ctrl＋點其他圖片加入多選"));return;
        }
        if(!Multiple){ClearPart();HideTextPreview();Picks.Add(Selected);}
        if(!Picks.Remove(index))Picks.Add(index);
        if(Picks.Count==1)
        {
            int only=Picks[0];Picks.Clear();PaintSelection();SelectPhoto(only);SetNote(L.T("已取消多選"));return;
        }
        if(!Picks.Contains(Selected))
        {
            var saved=Picks.ToArray();Picks.Clear();SelectPhoto(saved[0]);Picks.AddRange(saved);
        }
        PaintSelection();SetNote(L.F("已選 {0} 張 · Esc 取消", Picks.Count));
    }
    internal bool CancelExtra()
    {
        if(startPart!=null || marker!=null){ClearPart();return true;}
        if(!Multiple)return false;
        SelectPhoto(Selected);return true;
    }

    Point? startPart;
    Border? marker;
    ContextMenu? partMenu;
    internal Rect PartArea {get;private set;}
    internal int PartChoice {get;private set;}
    void ClearPart()
    {
        startPart=null;
        if(marker!=null)stage.Children.Remove(marker);
        marker=null;
        var menu=partMenu;partMenu=null;
        if(menu!=null)menu.IsOpen=false;
    }
    void WirePart(Button button,int index)
    {
        Rect bounds=Rect.Empty;
        Point Limit(Point p)=>new(Compat.Clamp(p.X,bounds.Left,bounds.Right),Compat.Clamp(p.Y,bounds.Top,bounds.Bottom));
        button.PreviewMouseLeftButtonDown+=(_,e)=>{
            if(e.ClickCount>1 || Keyboard.Modifiers!=ModifierKeys.None || Multiple || Peeking>=0 || PreviewingText)return;
            FrameworkElement? view=button.Content switch {Border b=>b,DockPanel {Tag:Image i}=>i,_=>null};
            var src=view is Border {Background:ImageBrush brush}?brush.ImageSource:(view as Image)?.Source;
            if(view==null || src==null)return;
            double ratio=Math.Min(view.ActualWidth/src.Width,view.ActualHeight/src.Height);
            if(ratio<=0)return;
            var size=new Size(src.Width*ratio,src.Height*ratio);
            bounds=new Rect(view.TranslatePoint(new Point((view.ActualWidth-size.Width)/2,(view.ActualHeight-size.Height)/2),stage),size);
            var pt=e.GetPosition(stage);
            if(bounds.Contains(pt))startPart=pt;
        };
        button.PreviewMouseMove+=(_,e)=>{
            if(startPart is not Point start || !button.IsMouseCaptured || e.LeftButton!=MouseButtonState.Pressed)return;
            var box=new Rect(start,Limit(e.GetPosition(stage)));
            if(marker==null)
            {
                if(box.Width<4 || box.Height<4)return;
                marker=new Border{IsHitTestVisible=false,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,
                    BorderThickness=new Thickness(2),BorderBrush=Skin.Primary,Background=UI.Brush("#40FFBD42")};
                stage.Children.Add(marker);
            }
            marker.Width=box.Width;marker.Height=box.Height;
            marker.RenderTransform=new TranslateTransform(box.Left,box.Top);
            PartArea=new Rect((box.Left-bounds.Left)/bounds.Width,(box.Top-bounds.Top)/bounds.Height,box.Width/bounds.Width,box.Height/bounds.Height);
        };
        button.LostMouseCapture+=(_,_)=>{if(startPart!=null)ClearPart();};
        button.PreviewMouseLeftButtonUp+=(_,e)=>{
            startPart=null;
            if(marker==null)return;
            e.Handled=true;button.ReleaseMouseCapture();
            if(marker.Width<3 || marker.Height<3){ClearPart();return;}
            var menu=partMenu=new ContextMenu{Placement=PlacementMode.MousePoint};
            void Add(string label,int choice)
            {
                var item=new MenuItem{Header=label};
                item.Click+=(_,_)=>{PartChoice=choice;try{Invoke(ShelfCommand.Part,index);}catch(Exception ex){UI.Error(ex.Message);}};
                menu.Items.Add(item);
            }
            Add(L.T("複製選取範圍"),0);Add(L.T("釘在桌面"),1);Add(L.T("辨識文字"),2);
            menu.Closed+=(_,_)=>{if(partMenu==menu)ClearPart();};
            menu.IsOpen=true;
        };
    }
}

internal sealed partial class Shelf
{
    internal static D.Rectangle Pixels(Rect area,int w,int h)
    {
        int x=Compat.Clamp((int)Math.Floor(area.X*w),0,w-1),y=Compat.Clamp((int)Math.Floor(area.Y*h),0,h-1);
        return D.Rectangle.FromLTRB(x,y,Compat.Clamp((int)Math.Ceiling(area.Right*w),x+1,w),Compat.Clamp((int)Math.Ceiling(area.Bottom*h),y+1,h));
    }
    async void Part(string file,Rect area)
    {
        try
        {
            using var source=new D.Bitmap(file);
            using var part=source.Clone(Pixels(area,source.Width,source.Height),D.Imaging.PixelFormat.Format32bppArgb);
            switch(Panel.PartChoice)
            {
                case 1:new PinWindow(Images.Source(part),!trial).Show();Panel.SetNote(L.T("已釘選局部圖片"));break;
                case 2:await UI.Ocr(part);break;
                default:Desktop.Copy(part);Panel.SetNote(L.T("已複製局部圖片"));break;
            }
        }
        catch(Exception ex){UI.Error(ex.Message);}
    }
    internal static D.Bitmap Join(string[] paths,bool vertical)
    {
        var sizes=paths.Select(path=>{
            using var stream=File.OpenRead(path);
            var frame=BitmapFrame.Create(stream,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None);
            return new D.Size(frame.PixelWidth,frame.PixelHeight);
        }).ToArray();
        int width=vertical?sizes.Max(s=>s.Width):sizes.Sum(s=>s.Width);
        int height=vertical?sizes.Sum(s=>s.Height):sizes.Max(s=>s.Height);
        if(width>32767 || height>32767 || (long)width*height>32000000)throw new IOException(L.T("拼接後的圖片過大，請減少張數。"));
        var result=new D.Bitmap(width,height);
        try
        {
            using var g=D.Graphics.FromImage(result);
            g.CompositingMode=D.Drawing2D.CompositingMode.SourceCopy;
            int x=0,y=0;
            foreach(string path in paths)
            {
                using var image=new D.Bitmap(path);
                g.DrawImageUnscaled(image,x,y);
                if(vertical)y+=image.Height;else x+=image.Width;
            }
            return result;
        }
        catch{result.Dispose();throw;}
    }
    internal static string[] SaveSet(string[] paths,string folder)
    {
        var options=new Preferences{Folder=folder,Pattern="PixelGrab_{yyyyMMdd}_{HHmmss}_{index}"};
        var done=new List<string>();
        foreach(string path in paths)
        {
            try{done.Add(Storage.Export(options,"PixelGrab",Mode.Region,"png",output=>{using var input=File.OpenRead(path);input.CopyTo(output);}));}
            catch(Exception e){throw new IOException(L.F("已儲存 {0} / {1} 張。", done.Count, paths.Length)+e.Message,e);}
        }
        return done.ToArray();
    }
    bool combining;
    internal bool Combining=>combining;
    async void Multi(ShelfCommand action,string[] paths)
    {
        if(combining || paths.Length<2)return;
        var panel=Panel;
        try
        {
            if(action==ShelfCommand.Compare){Compare(paths[0],paths[1]);return;}
            combining=true;
            panel.Actions.IsEnabled=false;
            if(action==ShelfCommand.Batch)
            {
                using var dialog=new F.FolderBrowserDialog {Description=L.T("選擇批次另存 PNG 的資料夾"),SelectedPath=prefs.Folder};
                if(dialog.ShowDialog()!=F.DialogResult.OK)return;
                string folder=dialog.SelectedPath;
                panel.SetNote(L.T("正在另存…"));
                var saved=await Task.Run(()=>SaveSet(paths,folder));
                panel.SetNote(L.F("已另存 {0} 張", saved.Length),saved[0]);return;
            }
            panel.SetNote(L.T("正在拼接…"));
            using var joined=await Task.Run(()=>Join(paths,action==ShelfCommand.Vertical));
            store.Add(joined);
            filter=Kind.All;page=0;
            RefreshList(L.F("已拼接 {0} 張 · {1} × {2}", paths.Length, joined.Width, joined.Height));
        }
        catch(Exception ex){panel.SetNote(L.T("操作未完成"));UI.Error(ex.Message);}
        finally{panel.Actions.IsEnabled=true;combining=false;}
    }
    internal Window Compare(string first,string second)
    {
        var w=new Window{MinWidth=350,MinHeight=260};
        UI.Surface(w,L.T("PixelGrab    /    圖片比較"),850,560);
        var root=new DockPanel{Margin=new Thickness(12)};
        var head=new DockPanel{Margin=new Thickness(0,0,0,10)};
        var stage=new Grid{Background=UI.Skin.ButtonFace,ClipToBounds=true,Cursor=Cursors.SizeWE};
        var a=new Image{Source=Storage.Thumb(first,1920,1440),Stretch=Stretch.Uniform};
        var b=new Image{Source=Storage.Thumb(second,1920,1440),Stretch=Stretch.Uniform};
        var left=new Grid{Background=UI.Skin.ButtonFace};left.Children.Add(a);
        stage.Children.Add(b);stage.Children.Add(left);
        var clip=new RectangleGeometry();left.Clip=clip;
        var line=new Border{Width=3,Background=UI.Skin.Primary,HorizontalAlignment=HorizontalAlignment.Left};
        var grip=new Border{HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center,
            Width=38,Height=29,Background=UI.Skin.Primary,Child=UI.Text("◀ ▶",12,UI.Skin.OnPrimary,true).Space(5,5,0,0)};
        stage.Children.Add(line);stage.Children.Add(grip);
        var slider=new Slider{Minimum=0,Maximum=100,Value=50,Margin=new Thickness(0,8,0,0)};
        void Update()
        {
            double x=stage.ActualWidth*slider.Value/100;
            clip.Rect=new Rect(0,0,x,stage.ActualHeight);
            line.RenderTransform=new TranslateTransform(x-1,0);
            grip.RenderTransform=new TranslateTransform(x-19,0);
        }
        void Slide(MouseEventArgs e)=>slider.Value=e.GetPosition(stage).X/Math.Max(1,stage.ActualWidth)*100;
        slider.ValueChanged+=(_,_)=>Update();stage.SizeChanged+=(_,_)=>Update();
        stage.MouseLeftButtonDown+=(_,e)=>{stage.CaptureMouse();Slide(e);};
        stage.MouseMove+=(_,e)=>{if(stage.IsMouseCaptured)Slide(e);};
        stage.MouseLeftButtonUp+=(_,_)=>stage.ReleaseMouseCapture();
        UI.Dock(head,UI.Btn(L.T("交換左右"),()=>{(a.Source,b.Source)=(b.Source,a.Source);}),Dock.Right);
        UI.Dock(head,UI.Btn(L.T("置中"),()=>slider.Value=50),Dock.Right);
        head.Children.Add(UI.Text(L.T("左右拖曳比較"),15,UI.Skin.Text,true));
        UI.Dock(root,head,Dock.Top);UI.Dock(root,slider,Dock.Bottom);root.Children.Add(stage);
        w.Content=root;w.KeyDown+=(_,e)=>{if(e.Key==Key.Escape)w.Close();};w.Show();return w;
    }
}
