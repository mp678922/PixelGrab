using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using System.Threading;
using System.Diagnostics;

namespace PixelGrab;

internal sealed partial class ShelfPanel
{
    internal Button? TextKey {get;private set;}
    internal bool Reading=>reader!=null;
    DockPanel? reader;
    Images.Scan? scan;
    CancellationTokenSource? pendingScan;
    static readonly SemaphoreSlim gate=new(1,1);
    internal static (Canvas pin,Canvas text) ToolArt()
    {
        var pin=new Canvas{Width=24,Height=24};
        var text=new Canvas{Width=24,Height=24};
        void Draw(Canvas c,string d,string color)
        {
            c.Children.Add(new System.Windows.Shapes.Path{Data=Geometry.Parse(d),Fill=UI.Brush(color)});
        }
        const string ink="#39253C";
        Draw(pin,"M2 22 L4 17 L10 11 L13 14 L7 20 Z",ink);
        Draw(pin,"M4 20 L10 13 L11 14 Z","#FFF3CE");
        Draw(pin,"M3 11 Q3 8 8 8 L10 6 L10 2 L14 3 Q16 2 18 4 L22 4 L21 9 Q23 14 18 16 L16 20 Q14 22 11 19 Z",ink);
        Draw(pin,"M5 11 Q5 10 9 10 L12 6 L12 4 L15 5 Q16 4 18 6 L20 6 L19 9 Q21 13 16 14 L14 18 Z","#FF878C");
        Draw(pin,"M8 10 L16 16 L14 19 L5 11 Z","#E95476");
        Draw(pin,"M6 10 L9 10 L16 16 L15 17 Z","#FFCE78");
        Draw(pin,"M12 5 L14 6 L11 9 L10 8 Z","#FFF9E2");
        Draw(pin,"M12 9 h2 v2 h-2 Z M17 10 h2 v2 h-2 Z M14 12 h2 v1 h-2 Z",ink);
        Draw(pin,"M4 1 L5 4 L8 5 L5 6 L4 9 L3 6 L0 5 L3 4 Z","#F3AC31");
        Draw(text,"M2 9 V2 H9 V4 H4 V9 Z M15 2 H22 V9 H20 V4 H15 Z M2 15 H4 V20 H9 V22 H2 Z M20 15 H22 V22 H15 V20 H20 Z",ink);
        Draw(text,"M6 6 H18 V10 H16 V9 H14 V16 H16 V18 H8 V16 H10 V9 H8 V10 H6 Z","#296B59");
        return (pin,text);
    }
    void AddPreviewTools()
    {
        var tools=new StackPanel();
        stage.Children.Add(new Viewbox {Child=tools,HorizontalAlignment=HorizontalAlignment.Right,
            VerticalAlignment=VerticalAlignment.Top,StretchDirection=StretchDirection.DownOnly,Margin=new Thickness(0,8,9,8)});
        Button Key(string label,Action action,Canvas art)
        {
            var key=UI.Btn("",action,tip:label);
            PaintButton(key,Skin.ButtonFace,Skin.Text,Skin.Line,6,1,true,2);
            key.Width=key.Height=34;key.Padding=new Thickness(0);
            key.HorizontalAlignment=HorizontalAlignment.Right;key.VerticalAlignment=VerticalAlignment.Top;
            key.Margin=new Thickness(0,2,0,2);
            key.Content=art;
            AutomationProperties.SetName(key,label);
            tools.Children.Add(key);
            return key;
        }
        var (pin,text)=ToolArt();
        Pin=Key(L.T("釘在桌面"),()=>Invoke(ShelfCommand.Pin,Selected),pin);
        TextKey=Key(L.T("滑過預覽文字 · 點擊放大選取"),EnterText,text);
        TextKey.MouseEnter+=(_,_)=>ShowTextPreview();
        stage.MouseLeave+=(_,_)=>HideTextPreview();
        Loaded+=(_,_)=>{PinWindow.Changed+=UpdatePin;UpdatePin();};
        Unloaded+=(_,_)=>PinWindow.Changed-=UpdatePin;
    }
    void StopScan()
    {
        HideTextPreview();pendingScan?.Cancel();pendingScan=null;
    }
    string? scannedFile;
    void StartScan()
    {
        StopScan();
        if(compact || !IsVisible || run==null || files==null || count==0)return;
        var item=files[Selected];
        if(item.Kind!=Kind.Photo || scannedFile!=item.Value){scan=null;scannedFile=null;UpdatePin();}
        if(item.Kind!=Kind.Photo || scan!=null)return;
        pendingScan=new CancellationTokenSource();
        _=Detect(item.Value,pendingScan);
    }
    async Task Detect(string file,CancellationTokenSource job)
    {
        try
        {
            var token=job.Token;
            await Task.Delay(480,token);
            await gate.WaitAsync(token);
            Images.Scan found;
            try {found=await Task.Run(()=>Images.ScanPhoto(file),token);}
            finally {gate.Release();}
            if(token.IsCancellationRequested || !IsVisible || files?[Selected].Value!=file)return;
            scan=found;scannedFile=file;UpdatePin();
        }
        catch(OperationCanceledException){}
        catch(Exception ex){Debug.WriteLine(ex);}
        finally {if(pendingScan==job)pendingScan=null;job.Dispose();}
    }
    internal Action<string> CopyText {get;set;}=s=>Clipboard.SetText(s);
    internal Button? FirstArea {get;private set;}
    internal void EnterText()
    {
        if(Reading || Peeking>=0 || scan is not {Areas.Length:>0} found || scannedFile==null)return;
        HideTextPreview();
        var source=Storage.Thumb(scannedFile,found.Width,found.Height);
        var view=new DockPanel{Margin=Gallery.Margin,Background=Skin.ButtonFace};
        var top=new DockPanel{Background=Skin.Footer,Height=34};
        UI.Dock(view,top,Dock.Top);
        var scroll=new ScrollViewer{HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        var canvas=new Canvas {Width=found.Width,Height=found.Height,Background=new ImageBrush(source){Stretch=Stretch.Fill},ClipToBounds=true};
        var overlay=new Canvas {Width=found.Width,Height=found.Height,RenderTransform=new RotateTransform(found.Angle,found.Width/2d,found.Height/2d)};
        canvas.Children.Add(overlay);
        var zoom=new ScaleTransform();canvas.LayoutTransform=zoom;
        scroll.Content=canvas;view.Children.Add(scroll);
        double magnify=1;
        void FitImage()
        {
            double scale=Math.Max(1,view.ActualWidth-19)/found.Width*magnify;
            zoom.ScaleX=zoom.ScaleY=scale;
        }
        view.SizeChanged+=(_,_)=>FitImage();
        void Add(string label,Action action)
        {
            var button=UI.Btn(label,action);
            button.Padding=new Thickness(6,1,6,1);button.MinHeight=24;
            UI.Dock(top,button,Dock.Right);
        }
        Add(L.T("完成"),ExitText);
        Add("＋",()=>{magnify=Math.Min(6,magnify*1.4);FitImage();});
        Add("－",()=>{magnify=Math.Max(.5,magnify/1.4);FitImage();});
        top.Children.Add(UI.Text(L.T("點選複製 · 右鍵翻譯"),13,Skin.Text,true).Space(7,0,0,0));
        AddAreas(overlay,found);
        reader=view;
        Gallery.Visibility=Visibility.Collapsed;root.Children.Add(view);
        SetNote(L.F("辨識到 {0} 個區塊", found.Areas.Length));
    }
    Canvas? previewLayer;
    EventHandler? alignPreview;
    internal bool PreviewingText=>previewLayer!=null;
    internal void ShowTextPreview()
    {
        if(PreviewingText || Reading || Peeking>=0 || scan is not {Areas.Length:>0} found || Latest==null)return;
        var image=Latest.Content switch
        {
            Border plain=>plain,
            DockPanel {Tag:Image tall}=> (FrameworkElement)tall,
            _=>null
        };
        if(image==null)return;
        var layer=new Canvas {ClipToBounds=true};
        var marks=new Canvas {Width=found.Width,Height=found.Height};
        AddAreas(marks,found);
        layer.Children.Add(marks);
        Rect previous=Rect.Empty;
        void Align()
        {
            if(previewLayer!=layer || !image.IsVisible)return;
            var corner=image.TranslatePoint(new Point(),layer);
            var bounds=new Rect(corner,image.RenderSize);
            if(bounds==previous)return;
            previous=bounds;
            double scale=Math.Min(bounds.Width/found.Width,bounds.Height/found.Height);
            var matrix=Matrix.Identity;
            matrix.RotateAt(found.Angle,found.Width*.5,found.Height*.5);
            matrix.Scale(scale,scale);
            matrix.Translate(bounds.X+(bounds.Width-found.Width*scale)*.5,bounds.Y+(bounds.Height-found.Height*scale)*.5);
            marks.RenderTransform=new MatrixTransform(matrix);
            layer.Clip=new RectangleGeometry(new Rect(Latest.TranslatePoint(new Point(2,2),layer),
                new Size(Math.Max(0,Latest.ActualWidth-4),Math.Max(0,Latest.ActualHeight-4))));
        }
        previewLayer=layer;
        stage.Children.Insert(1,layer);
        alignPreview=(_,_)=>Align();layer.LayoutUpdated+=alignPreview;
        layer.UpdateLayout();Align();
    }
    internal void HideTextPreview()
    {
        if(previewLayer==null)return;
        previewLayer.LayoutUpdated-=alignPreview;alignPreview=null;
        stage.Children.Remove(previewLayer);
        previewLayer=null;FirstArea=null;
    }
    void AddAreas(Canvas overlay,Images.Scan found)
    {
        var fill=UI.Brush("#2228BFA1");
        var edge=UI.Brush("#DC137C69");
        var hoverFill=UI.Brush("#60FFCA56");
        foreach(var area in found.Areas)
        {
            var b=area.Box;
            var key=new Button{Content="",ToolTip=area.Text,Cursor=Cursors.Hand};
            PaintButton(key,Skin.ButtonFace,Skin.Text,Skin.Line,2);
            key.Background=fill;key.BorderBrush=edge;
            key.BorderThickness=new Thickness(Math.Max(1,b.Height*.045));
            double pad=Math.Max(1.5,b.Height*.13);
            key.Width=b.Width+2*pad;key.Height=b.Height+2*pad;
            Canvas.SetLeft(key,b.Left-pad);Canvas.SetTop(key,b.Top-pad);
            AutomationProperties.SetName(key,area.Text);
            key.MouseEnter+=(_,_)=>key.Background=hoverFill;
            key.MouseLeave+=(_,_)=>key.Background=fill;
            bool Copy()
            {
                try {CopyText(area.Text);}
                catch(Exception ex){Debug.WriteLine(ex);SetNote(L.T("複製失敗，請再點一次"));return false;}
                HideTextPreview();ExitText();
                SetNote(L.T("已複製這段文字"));return true;
            }
            key.Click+=(_,_)=>Copy();
            key.PreviewMouseRightButtonUp+=(_,e)=>{
                e.Handled=true;
                var menu=new ContextMenu();
                var item=new MenuItem{Header=L.T("複製並開啟 Google 翻譯（自行貼上）")};
                item.Click+=(_,_)=>{
                    if(!Copy())return;
                    try
                    {
                        Process.Start(new ProcessStartInfo("https://translate.google.com/?sl=auto&tl=zh-TW&op=translate"){UseShellExecute=true})?.Dispose();
                        SetNote(L.T("已複製，請到翻譯頁貼上"));
                    }
                    catch(Exception ex){Debug.WriteLine(ex);SetNote(L.T("已複製，無法開啟瀏覽器"));}
                };
                menu.Items.Add(item);menu.IsOpen=true;
            };
            overlay.Children.Add(key);FirstArea??=key;
        }
    }
    internal void ExitText()
    {
        if(reader==null)return;
        root.Children.Remove(reader);reader=null;FirstArea=null;
        Gallery.Visibility=Visibility.Visible;
        if(IsVisible && IsKeyboardFocusWithin)TextKey?.Focus();
    }
}
