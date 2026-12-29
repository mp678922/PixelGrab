using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Runtime.InteropServices;

namespace PixelGrab;

internal sealed partial class Shelf
{
    Entry[] current=[];
    Entry? removedItem;
    int removedAt;
    Popup? zoom;
    bool temporary;
    void StartUndo(){removedAt=Environment.TickCount;expire.Start();}
    void Countdown()
    {
        if(expire.IsEnabled && Content is ShelfPanel view)
            view.Undo.Content=L.F("復原 {0}s", Math.Max(1,12-(Environment.TickCount-removedAt)/1000));
    }
    void RemoveEntry(Entry entry)
    {
        if(entry.Star){Panel.SetNote(L.T("請用右鍵取消收藏"));return;}
        if(entry.Kind==Kind.Photo){Remove(entry.Value);return;}
        library.Update(entry,null,prefs.SaveOcr);
        Forget();removedItem=entry;StartUndo();RefreshList(L.T("已移除紀錄"));
    }
    void TryCopy(Entry item,int index)
    {
        try { CopyEntry(item);Panel.Copied(index); }
        catch(ExternalException) {Panel.SetNote(L.T("剪貼簿忙碌，請再按複製"));}
        catch(FileNotFoundException) when(item.Kind==Kind.Gif){Locate(item);}
    }
    void Locate(Entry entry)
    {
        var dialog=new Microsoft.Win32.OpenFileDialog {Title=L.T("重新指定 GIF"),Filter=L.T("GIF 動圖|*.gif"),FileName=Path.GetFileName(entry.Value)};
        if(dialog.ShowDialog(this)!=true)return;
        using(var check=new GifSource(dialog.FileName))using(check.Frame(0)){}
        library.Update(entry,entry with {Value=dialog.FileName,Pointer=null},prefs.SaveOcr);
        int i=Panel.Selected;
        RefreshList(L.T("已重新連結"),dialog.FileName);Panel.SelectPhoto(i);
    }
    void ImportMedia(string file)
    {
        switch(Path.GetExtension(file).ToLowerInvariant())
        {
            case ".gif":ImportGif(file);break;
            case ".png":case ".jpg":case ".jpeg":case ".bmp":
                new Editor(Storage.Open(file),prefs,store:store,unretained:true).Show();break;
            default: Panel.SetNote(L.T("支援 PNG、JPG、BMP 或 GIF"));break;
        }
    }
    void CloseZoom(){if(zoom!=null){zoom.IsOpen=false;zoom.Child=null;zoom=null;}}
    internal bool HandleShelfKey(Key key,ModifierKeys mods,bool repeat)
    {
        if(zoom!=null){if(key==Key.Escape)CloseZoom();return true;}
        if(mods==ModifierKeys.Control)
        {
            if(key==Key.Z){if(!repeat)Restore();return true;}
            if(key==Key.V)
            {
                if(repeat)return true;
                if(Clipboard.ContainsFileDropList() && Clipboard.GetFileDropList() is {Count:>0} list) ImportMedia(list[0]!);
                else if(Clipboard.GetImage() is {} bmp)
                {
                    using var ms=new MemoryStream();
                    var png=new System.Windows.Media.Imaging.PngBitmapEncoder();
                    png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));png.Save(ms);ms.Position=0;
                    using var image=new D.Bitmap(ms);
                    new Editor(new D.Bitmap(image),prefs,store:store,unretained:true).Show();
                }
                else Panel.SetNote(L.T("剪貼簿裡沒有圖片"));
                return true;
            }
        }
        if(current.Length==0)return false;
        int i=Panel.Selected;
        var item=current[i];
        if(Panel.Multiple && (key==Key.Delete || mods==ModifierKeys.Control && key is Key.C or Key.S))
        {
            if(key==Key.S && !repeat)Multi(ShelfCommand.Batch,Panel.Picks.Select(n=>current[n].Value).ToArray());
            else Panel.SetNote(L.T("請用下方按鈕操作多張圖片"));
            return true;
        }
        if(mods==ModifierKeys.Control && key is Key.C or Key.S)
        {
            Panel.EndPeek();
            if(key==Key.S && item.Kind==Kind.Color && item.Star){Panel.SetNote(L.T("已收藏色票"));return true;}
            if(!repeat){if(key==Key.C) TryCopy(item,i);else SaveEntry(item);}
            return true;
        }
        if(mods!=ModifierKeys.None)return false;
        if(key==Key.Delete){if(!repeat)RemoveEntry(item);return true;}
        if(key==Key.Space && item.Kind==Kind.Photo && (Keyboard.FocusedElement is not Button b || b==Latest || b.Parent is Grid g && g.Parent==Panel.Tiles))
        {
            if(repeat)return true;
            Panel.EndPeek();
            var area=SystemParameters.WorkArea;
            zoom=new Popup {PlacementTarget=this,Placement=PlacementMode.Center,IsHitTestVisible=false,
                Child=new Border {Background=UI.Skin.Paper,Padding=new Thickness(5),Child=new Image {
                    Source=Storage.Thumb(item.Value,1600,1200),Stretch=Stretch.Uniform,MaxWidth=area.Width*.8,MaxHeight=area.Height*.8}}};
            zoom.IsOpen=true;return true;
        }
        int delta=key switch {Key.Left=>-1,Key.Right=>1,Key.Up=>-Panel.Tiles.Columns,Key.Down=>Panel.Tiles.Columns,_=>0};
        if(delta==0)return false;
        Panel.SelectPhoto(Compat.Clamp(i+delta,0,current.Length-1));
        Latest?.Focus();return true;
    }
    void RestoreLocation(){if(temporary){Place();temporary=false;}}
    internal static D.Rectangle AvoidArea(D.Rectangle r,D.Rectangle shot,D.Rectangle work)
    {
        if(!r.IntersectsWith(shot))return r;
        var choices=new[]{new D.Point(shot.Left-r.Width-8,r.Y),new D.Point(shot.Right+8,r.Y),
            new D.Point(r.X,shot.Top-r.Height-8),new D.Point(r.X,shot.Bottom+8)};
        if(r.Width>work.Width || r.Height>work.Height)return r;
        return choices.Select(pt=>new D.Rectangle(Compat.Clamp(pt.X,work.Left,work.Right-r.Width),
                Compat.Clamp(pt.Y,work.Top,work.Bottom-r.Height),r.Width,r.Height))
            .Where(t=>!t.IntersectsWith(shot))
            .OrderBy(t=>Math.Abs(t.X-r.X)+Math.Abs(t.Y-r.Y)).DefaultIfEmpty(r).First();
    }
    internal void Avoid(D.Rectangle? captured)
    {
        RestoreLocation();
        if(!prefs.Dodge || Topmost || captured is not {} shot)return;
        var handle=new WindowInteropHelper(this).Handle;
        if(!Desktop.GetWindowRect(handle,out var box))return;
        var dest=AvoidArea(box.Bounds,shot,F.Screen.FromRectangle(box.Bounds).WorkingArea);
        if(dest==box.Bounds)return;
        temporary=true;
        Desktop.SetWindowPos(handle,IntPtr.Zero,dest.X,dest.Y,0,0,0x15);
    }
}

internal sealed class PinWindow:Window
{
    static readonly List<PinWindow> pins=[];
    readonly string sourceFile;
    internal static bool Any=>pins.Count>0;
    internal static bool ContainsFile(string file)=>pins.Any(pin=>string.Equals(pin.sourceFile,file,StringComparison.OrdinalIgnoreCase));
    internal static event Action? Changed;
    internal static PinWindow[] Conceal(bool enabled)
    {
        if(!enabled)return [];
        var active=pins.Where(w=>w.IsVisible).ToArray();
        foreach(var w in active)w.Hide();
        return active;
    }
    internal static void RestorePins(PinWindow[] hidden)
    {
        foreach(var w in hidden)if(pins.Contains(w))w.Show();
    }
    [DllImport("user32.dll")]static extern int GetWindowLong(IntPtr h,int index);
    [DllImport("user32.dll")]static extern int SetWindowLong(IntPtr h,int index,int style);
    internal bool Transparent=> (GetWindowLong(new WindowInteropHelper(this).Handle,-20)&32)!=0;
    static HideKey? peek;
    // Only register while pins exist. Poll for release only while the key is held.
    sealed class HideKey:F.NativeWindow,IDisposable
    {
        readonly F.Timer release=new(){Interval=40};
        internal readonly bool Bound;
        PinWindow[] hidden=[];
        internal HideKey()
        {
            CreateHandle(new F.CreateParams{Parent=new IntPtr(-3)});
            Bound=Desktop.RegisterHotKey(Handle,1,0x4006,72);
            release.Tick+=(_,_)=>{
                if(Desktop.GetAsyncKeyState(72)<0 && Desktop.GetAsyncKeyState(16)<0 && Desktop.GetAsyncKeyState(17)<0)return;
                release.Stop();RestorePins(hidden);hidden=[];
            };
        }
        protected override void WndProc(ref F.Message m)
        {
            if(m.Msg==0x312 && !release.Enabled){hidden=Conceal(true);release.Start();}
            base.WndProc(ref m);
        }
        public void Dispose(){release.Dispose();if(Bound)Desktop.UnregisterHotKey(Handle,1);DestroyHandle();}
    }
    internal static int Snap(int position,int distance,params int[] targets)
    {
        int result=position;
        foreach(int t in targets)if(Math.Abs(t-position)<=distance){result=t;distance=Math.Abs(t-position)-1;}
        return result;
    }
    void Align()
    {
        var hwnd=new WindowInteropHelper(this).Handle;
        if(!Desktop.GetWindowRect(hwnd,out var rect))return;
        var r=rect.Bounds;var work=F.Screen.FromHandle(hwnd).WorkingArea;
        int d=(int)(10*VisualTreeHelper.GetDpi(this).DpiScaleX);
        var xs=new List<int>{work.Left,work.Right-r.Width};
        var ys=new List<int>{work.Top,work.Bottom-r.Height};
        foreach(var other in pins)
        {
            if(other==this || !other.IsVisible || !Desktop.GetWindowRect(new WindowInteropHelper(other).Handle,out var b))continue;
            var p=b.Bounds;
            if(r.Top<p.Bottom+d && r.Bottom>p.Top-d)xs.AddRange([p.Left-r.Width,p.Right,p.Left,p.Right-r.Width]);
            if(r.Left<p.Right+d && r.Right>p.Left-d)ys.AddRange([p.Top-r.Height,p.Bottom,p.Top,p.Bottom-r.Height]);
        }
        Desktop.SetWindowPos(hwnd,IntPtr.Zero,Snap(r.X,d,xs.ToArray()),Snap(r.Y,d,ys.ToArray()),0,0,0x15);
    }
    internal void Pass(bool on)
    {
        var h=new WindowInteropHelper(this).Handle;
        int style=GetWindowLong(h,-20);
        SetWindowLong(h,-20,on?style|32:style&~32);
    }
    internal static F.ToolStripItem Commands(F.ContextMenuStrip menu)
    {
        var group=new F.ToolStripMenuItem(L.F("桌面釘圖（{0}）", pins.Count));
        group.DropDownItems.Add(L.T("解除全部滑鼠穿透"),null,(_,_)=>{foreach(var w in pins)w.Pass(false);});
        group.DropDownItems.Add(L.T("關閉全部釘圖"),null,(_,_)=>{foreach(var w in pins.ToArray())w.Close();});
        menu.Items.Insert(Math.Min(1,menu.Items.Count),group);return group;
    }
    readonly Image photo=new(){Stretch=Stretch.Fill,Cursor=Cursors.SizeAll};
    readonly ScrollViewer viewport=new();
    readonly int pixelsWide,pixelsHigh;
    readonly BitmapSource small;
    readonly FileStream? originalFile;
    BitmapImage Decode(FileStream stream,int width)
    {
        stream.Position=0;
        var bitmap=new BitmapImage();
        bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;
        bitmap.StreamSource=stream;bitmap.DecodePixelWidth=width;bitmap.EndInit();
        bitmap.Freeze();return bitmap;
    }
    internal readonly Thumb Grip=new(){Width=22,Height=22,VerticalAlignment=VerticalAlignment.Bottom,
        HorizontalAlignment=HorizontalAlignment.Right,Cursor=Cursors.SizeNWSE,ToolTip=L.T("拖曳調整大小 · 雙擊還原")};
    internal Image Picture=>photo;
    bool original;
    internal void RestoreSize()=>Scale(0,true,true);
    void Scale(double width,bool actual=false,bool reposition=false)
    {
        original=actual;
        var dpi=VisualTreeHelper.GetDpi(this);
        var handle=new WindowInteropHelper(this).Handle;
        var work=(handle==IntPtr.Zero?F.Screen.FromPoint(F.Cursor.Position):F.Screen.FromHandle(handle)).WorkingArea;
        double maxW=work.Width/dpi.DpiScaleX-10,maxH=work.Height/dpi.DpiScaleY-10;
        double ratio=pixelsHigh*dpi.DpiScaleX/(pixelsWide*dpi.DpiScaleY);
        double w=actual?pixelsWide/dpi.DpiScaleX:Math.Min(Math.Min(maxW,maxH/ratio),Math.Max(32,width));
        double h=actual?pixelsHigh/dpi.DpiScaleY:w*ratio;
        var bars=actual && (w>maxW || h>maxH);
        viewport.HorizontalScrollBarVisibility=viewport.VerticalScrollBarVisibility=bars?ScrollBarVisibility.Auto:ScrollBarVisibility.Disabled;
        if(originalFile!=null)
        {
            bool detail=actual || w*dpi.DpiScaleX>small.PixelWidth*1.1;
            if(detail && ReferenceEquals(photo.Source,small))photo.Source=Decode(originalFile,0);
            else if(!detail)photo.Source=small;
        }
        photo.Width=w;photo.Height=h;
        Width=Math.Max(28,Math.Min(w+(h>maxH?SystemParameters.VerticalScrollBarWidth:0),maxW)+4);
        Height=Math.Max(28,Math.Min(h+(w>maxW?SystemParameters.HorizontalScrollBarHeight:0),maxH)+4);
        if(reposition && handle!=IntPtr.Zero && Desktop.GetWindowRect(handle,out var box))
        {
            int x=Compat.Clamp(box.Left,work.Left,Math.Max(work.Left,work.Right-(int)Math.Ceiling(Width*dpi.DpiScaleX)));
            int y=Compat.Clamp(box.Top,work.Top,Math.Max(work.Top,work.Bottom-(int)Math.Ceiling(Height*dpi.DpiScaleY)));
            Desktop.SetWindowPos(handle,IntPtr.Zero,x,y,0,0,0x15);
        }
    }
    internal PinWindow(string file,bool allowPass=true):this(file,null,allowPass){}
    internal PinWindow(BitmapSource source,bool allowPass=true):this("",source,allowPass){}
    PinWindow(string file,BitmapSource? source,bool allowPass)
    {
        sourceFile=file;
        if(source!=null)
        {
            pixelsWide=source.PixelWidth;pixelsHigh=source.PixelHeight;
            small=source;photo.Source=small;
        }
        else
        {
        // Large pins start as a bounded preview. The open handle also survives
        // history rotation, so 1:1 can still use the original after eviction.
        var input=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete);
        try
        {
            var header=BitmapFrame.Create(input,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None);
            pixelsWide=header.PixelWidth;pixelsHigh=header.PixelHeight;
            int width=Math.Max(1,(int)(pixelsWide*Math.Min(1,1920d/Math.Max(pixelsWide,pixelsHigh))));
            small=Decode(input,width);photo.Source=small;
            if(width<pixelsWide)originalFile=input;
        }
        finally {if(originalFile==null)input.Dispose();}
        }
        Title=L.T("PixelGrab 釘圖");WindowStyle=WindowStyle.None;AllowsTransparency=true;
        ResizeMode=ResizeMode.NoResize;ShowInTaskbar=false;ShowActivated=false;Topmost=true;
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        UseLayoutRounding=true;SnapsToDevicePixels=true;
        var layout=new Grid();
        viewport.Content=photo;layout.Children.Add(viewport);
        Grip.Template=(ControlTemplate)Application.Current.FindResource("PinGrip");
        Grip.Opacity=0;
        MouseEnter+=(_,_)=>Grip.Opacity=1;
        MouseLeave+=(_,_)=>{if(!Grip.IsDragging)Grip.Opacity=0;};
        Grip.DragCompleted+=(_,_)=>Grip.Opacity=IsMouseOver?1:0;
        Grip.DragDelta+=(_,e)=>{
            double k=pixelsHigh/(double)pixelsWide;
            Scale(Width-4+(e.HorizontalChange+k*e.VerticalChange)/(1+k*k));
        };
        Grip.PreviewMouseLeftButtonDown+=(_,e)=>{if(e.ClickCount==2){e.Handled=true;RestoreSize();}};
        layout.Children.Add(Grip);
        Content=new Border{Background=UI.Skin.Paper,BorderBrush=UI.Skin.Line,BorderThickness=new Thickness(2),Child=layout};
        void Fit()=>Scale(Math.Min(500,pixelsWide/VisualTreeHelper.GetDpi(this).DpiScaleX),false,true);
        Scale(Math.Min(500,pixelsWide));
        DpiChanged+=(_,_)=>Dispatcher.BeginInvoke(new Action(()=>Scale(Width-4,original,true)));
        Point? press=null;
        photo.MouseLeftButtonDown+=(_,e)=>{
            if(e.ClickCount==2){press=null;RestoreSize();e.Handled=true;}
            else press=e.GetPosition(this);
        };
        photo.MouseLeftButtonUp+=(_,_)=>press=null;
        photo.MouseMove+=(_,e)=>{
            if(e.LeftButton!=MouseButtonState.Pressed){press=null;return;}
            if(press is Point start && (start-e.GetPosition(this)).Length>=3){press=null;DragMove();Align();}
        };
        PreviewMouseWheel+=(_,e)=>{
            if(Keyboard.Modifiers==ModifierKeys.Control)Opacity=Compat.Clamp(Opacity+.1*Math.Sign(e.Delta),.2,1);
            else Scale((Width-4)*(e.Delta>0?1.12:1/1.12),false,true);
            e.Handled=true;
        };
        KeyDown+=(_,e)=>{if(e.Key==Key.Escape)Close();};
        var menu=ContextMenu=new ContextMenu();
        void Add(string caption,Action run){var item=new MenuItem{Header=caption};item.Click+=(_,_)=>run();menu.Items.Add(item);}
        Add(L.F("回到原尺寸  {0} × {1}", pixelsWide, pixelsHigh),RestoreSize);
        Add(L.T("回到小圖"),Fit);
        menu.Items.Add(new Separator());
        foreach(int level in new[]{100,75,50,25})Add(L.F("不透明度 {0}%", level),()=>Opacity=level/100d);
        if(allowPass)Add(L.T("滑鼠穿透（從系統匣解除）"),()=>Pass(true));
        Add(L.T("關閉釘圖   Esc"),Close);
        photo.ToolTip=L.T("拖曳靠邊吸附 · Ctrl＋滾輪調整透明度 · 雙擊原尺寸");
        SourceInitialized+=(_,_)=>{pins.Add(this);
            if(allowPass && peek==null)peek=new HideKey();
            if(allowPass && peek?.Bound==true)photo.ToolTip+=L.T(" · 按住 Ctrl＋Shift＋H 暫藏全部");
            Changed?.Invoke();};
        Closed+=(_,_)=>{pins.Remove(this);if(pins.Count==0){peek?.Dispose();peek=null;}photo.Source=null;originalFile?.Dispose();Changed?.Invoke();};
    }
}
