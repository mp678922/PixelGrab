using System;
using System.Linq;
using System.Drawing;
using System.IO;
using PixelGrab;
using W=System.Windows;
using C=System.Windows.Controls;
internal static partial class Checks
{
    static void CheckFeedback(string root,Bitmap sample,bool desktop)
    {
        var store=new Storage(Path.Combine(root,"feedback"));
        var fresh=store.Read();
        Check(fresh.For(Mode.Region).Display==0 && fresh.ResultDisplay==0 && !fresh.PrivateTips,"70 first run defaults to floating");
        for(int i=0;i<4;i++)
        {
            fresh.For(Mode.Region).Display=i;
            Check(fresh.Clone().ResultDisplay==i && fresh.For(Mode.Region).WithPreset(1).Display==i,"70 display roundtrip "+i);
        }
        Check(Controller.Outcome(false,true,false)=="已加入歷史" && Controller.Outcome(false,true,true)=="已儲存圖片","70 outcome never claims false copy");
        var work=new Rectangle(-1920,0,1920,1040);
        var pos=CaptureTip.Corner(work,new Size(348,138),new Rectangle(-450,700,450,340),0);
        Check(pos.X< -1500 && pos.Y>850,"70 auto avoids capture on negative origin");
        if(!desktop)return;
        var sandbox=new Storage(Directory.CreateDirectory(Path.Combine(root,"sandbox70")).FullName);
        using(var trial=new Controller(sandbox,()=>{},true))
        {
            W.Application.Current.Dispatcher.BeginInvoke(new Action(()=>{
                var wizard=W.Application.Current.Windows.OfType<Welcome>().Single();
                var choices=((C.DockPanel)wizard.Content).Children.OfType<C.StackPanel>().Single();
                ((C.Button)choices.Children[1]).RaiseEvent(new W.RoutedEventArgs(C.Primitives.ButtonBase.ClickEvent));
            }));
            trial.Start(false,true);
            Check(!sandbox.FirstRun && sandbox.Read().Folder.StartsWith(sandbox.Root) && File.Exists(Path.Combine(sandbox.Root,"PixelGrab.lnk")) && !File.Exists(Path.Combine(sandbox.Root,"print-screen.json")),"70 first run sandbox with simulated startup");
            Capture(trial.Shelf,root,"trial70");
            trial.Shelf.Close();
        }
        var before=Desktop.GetForegroundWindow();
        fresh.For(Mode.Region).Display=0;fresh.For(Mode.Region).Copy=false;
        fresh.For(Mode.Region).CaptureSound=false;fresh.PauseTips=false;store.Write(fresh);
        using var app=new Controller(store,()=>{});
        app.Output(sample,Mode.Region,"test");
        var tip=app.TipWindow!;
        Check(tip!=null && tip.IsVisible && !app.HasShelf && !tip.ShowActivated && Desktop.GetForegroundWindow()==before,"70 floating feedback does not create shelf or steal focus");
        Capture(tip!,root,"tip70");
        Check(tip!.Current is {Pin:not null,Read:not null} && File.Exists(tip.Current.DragFile),"78 notification shares the existing PNG and offers pin and OCR");
        tip.PreviewButton!.RaiseEvent(new W.Input.MouseEventArgs(W.Input.Mouse.PrimaryDevice,0){RoutedEvent=W.UIElement.MouseEnterEvent});
        if(tip.PreviewButton.Parent is C.DockPanel body)
            body.RaiseEvent(new W.Input.MouseEventArgs(W.Input.Mouse.PrimaryDevice,0){RoutedEvent=W.UIElement.MouseEnterEvent});
        Capture(tip,root,"quick78");
        Check(CaptureTip.Grace(50)==2000 && CaptureTip.Grace(3527)==3527,"85 leave grants two seconds without shortening a longer notice");
        var action=tip.PrimaryButton!;
        action.RaiseEvent(new W.Input.MouseEventArgs(W.Input.Mouse.PrimaryDevice,0){RoutedEvent=W.UIElement.MouseEnterEvent});
        double remaining=tip.Remaining;
        System.Threading.Thread.Sleep(25);
        Check(tip.Paused && tip.Remaining==remaining,"85 hovering an action freezes even with general hover pause off");
        action.RaiseEvent(new W.Input.MouseEventArgs(W.Input.Mouse.PrimaryDevice,0){RoutedEvent=W.UIElement.MouseLeaveEvent});
        Check(!tip.Paused && tip.Remaining>1900,"85 notification countdown resumes on button leave");
        tip!.Suspend();Check(!tip.IsVisible,"70 hidden before next capture");
        app.Output(sample,Mode.Region,"test");
        Check(tip.Count==2 && tip.IsVisible && tip.Current?.Preview!=null,"70 quick captures share one window");
        Capture(tip,root,"burst70");
        SimulateCaptureHotkey();
        tip.PrimaryButton!.RaiseEvent(new W.RoutedEventArgs(C.Primitives.ButtonBase.ClickEvent));
        void Idle()=>W.Threading.Dispatcher.CurrentDispatcher.Invoke(()=>{},W.Threading.DispatcherPriority.ApplicationIdle);
        Idle();
        var editor=W.Application.Current.Windows.OfType<Editor>().Single(w=>w.IsVisible);
        Check(editor.IsActive && Desktop.GetForegroundWindow()==new W.Interop.WindowInteropHelper(editor).Handle &&
            W.Input.Keyboard.FocusedElement is C.Image,"72 edit from notification activates canvas");
        Check(!app.ExitForMaintenance() && editor.IsVisible,"74 maintenance cannot interrupt an open editor");
        editor.Discard();
        app.Output(sample,Mode.Region,"test");
        SimulateCaptureHotkey();
        tip.HistoryButton!.RaiseEvent(new W.RoutedEventArgs(C.Primitives.ButtonBase.ClickEvent));
        Idle();
        Check(app.Shelf.IsActive && app.Shelf.Latest?.IsKeyboardFocused==true && !app.Shelf.ShowActivated,"72 notification header focuses history without changing passive policy");
        Check(tip.Current==null && tip.Content==null && !tip.IsVisible,"70 dismiss releases payload");
        app.Shelf.Reveal();
        var panel=(ShelfPanel)app.Shelf.Content;
        Check(panel.Pin?.Visibility==W.Visibility.Visible,"70 photo pin visible");
        panel.Pin!.RaiseEvent(new W.RoutedEventArgs(C.Primitives.ButtonBase.ClickEvent));
        var pin=W.Application.Current.Windows.OfType<PinWindow>().Single();
        pin.UpdateLayout();
        Check(panel.Pin.Visibility==W.Visibility.Collapsed,"72 hide pin while open");
        panel.Pin.RaiseEvent(new W.RoutedEventArgs(C.Primitives.ButtonBase.ClickEvent));
        Check(W.Application.Current.Windows.OfType<PinWindow>().Count()==1,"72 suppress duplicate pin");
        var startWidth=pin.Width;
        pin.Grip.RaiseEvent(new C.Primitives.DragDeltaEventArgs(-85,-15){RoutedEvent=C.Primitives.Thumb.DragDeltaEvent});
        Check(pin.Width<startWidth && Math.Abs(pin.Picture.Width/pin.Picture.Height-sample.Width/(double)sample.Height)<.01,"71 proportional corner drag");
        ((C.MenuItem)pin.ContextMenu.Items[0]).RaiseEvent(new W.RoutedEventArgs(C.MenuItem.ClickEvent));
        pin.UpdateLayout();
        var dpi=W.Media.VisualTreeHelper.GetDpi(pin);
        Check(Math.Abs(pin.Picture.Width*dpi.DpiScaleX-sample.Width)<1 && Math.Abs(pin.Picture.Height*dpi.DpiScaleY-sample.Height)<1,"71 restore source pixels");
        pin.Grip.Opacity=1;
        Capture(pin,root,"pin71");
        var hidden=PinWindow.Conceal(true);
        Check(!pin.IsVisible && panel.Pin.Visibility==W.Visibility.Collapsed && hidden.Length==1,"70 pin icon and concealment");
        PinWindow.RestorePins(hidden);Check(pin.IsVisible,"70 pin recovers after capture");pin.Close();
        Check(panel.Pin.Visibility==W.Visibility.Visible,"72 pin returns after closing");
        using(var wide=new Bitmap(2400,365))
        {
            var isolated=new Storage(Path.Combine(root,"pins71"));var filename=isolated.Add(wide);
            var large=new PinWindow(filename){WindowStartupLocation=W.WindowStartupLocation.Manual,Left=-15000};
            large.Show();large.UpdateLayout();
            Check(((W.Media.Imaging.BitmapSource)large.Picture.Source).PixelWidth<=1920,"71 large pin begins with reduced bitmap");
            File.Delete(filename);large.RestoreSize();large.UpdateLayout();
            Check(((W.Media.Imaging.BitmapSource)large.Picture.Source).PixelWidth==2400,"71 1:1 remains available after temporary file eviction");
            ((C.MenuItem)large.ContextMenu.Items[1]).RaiseEvent(new W.RoutedEventArgs(C.MenuItem.ClickEvent));
            Check(((W.Media.Imaging.BitmapSource)large.Picture.Source).PixelWidth<=1920,"71 returning to small size releases full bitmap");
            large.Close();
        }
        using var other=new Bitmap(70,90);
        store.Add(other);app.Shelf.ShowRecent();panel=(ShelfPanel)app.Shelf.Content;
        panel.SelectPhoto(1);panel.Peek(0);
        Check(panel.Pin!.Visibility==W.Visibility.Collapsed,"70 pin hidden over temporary peek");
        panel.EndPeek();
        app.Shelf.PrepareCapture();app.Output(sample,Mode.Region,"test");
        Check(panel.Selected==1 && panel==app.Shelf.Content && panel.Pin.Visibility==W.Visibility.Visible,"70 retain selection while browsing");
        Capture(app.Shelf,root,"pending70");
        app.Shelf.ShowRecent();
        Check(panel!=app.Shelf.Content && ((ShelfPanel)app.Shelf.Content).Selected==0,"70 pending button returns latest");
        using var words=new Bitmap(780,320);
        using(var g=Graphics.FromImage(words))
        {
            g.Clear(Color.White);
            using var font=new Font("Microsoft JhengHei UI",30,FontStyle.Bold);
            g.DrawString("PixelGrab 12345",font,Brushes.DarkGreen,38,44);
            g.DrawString("點選這一行 67890",font,Brushes.Black,38,146);
        }
        var path=store.Add(words);
        var result=System.Threading.Tasks.Task.Run(()=>Images.ScanPhoto(path)).GetAwaiter().GetResult();
        Check(result.Areas.Length>=2 && result.Areas.Any(x=>x.Text.Replace(" ","").Contains("12345")),"71 OCR separate text lines");
        app.Shelf.ShowRecent();panel=(ShelfPanel)app.Shelf.Content;
        var loop=new W.Threading.DispatcherFrame();
        var watch=System.Diagnostics.Stopwatch.StartNew();
        var timer=new W.Threading.DispatcherTimer {Interval=TimeSpan.FromMilliseconds(50)};
        timer.Tick+=(_,_)=>{if(panel.TextKey?.IsVisible==true || watch.ElapsedMilliseconds>6000)loop.Continue=false;};
        timer.Start();W.Threading.Dispatcher.PushFrame(loop);timer.Stop();
        Check(panel.TextKey!.IsVisible,"71 detect only on visible preview");
        Capture(app.Shelf,root,"tools71");
        var posPin=panel.Pin!.TranslatePoint(new W.Point(),panel);
        var posText=panel.TextKey.TranslatePoint(new W.Point(),panel);
        Check(Math.Abs(posText.X-posPin.X)<1 && posText.Y>posPin.Y+30,"72 vertically aligned tools");
        void HoverText()=>panel.TextKey.RaiseEvent(new W.Input.MouseEventArgs(W.Input.Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=W.Input.Mouse.MouseEnterEvent});
        string? inline=null;
        panel.CopyText=content=>inline=content;
        HoverText();
        Capture(app.Shelf,root,"hover72");
        Check(panel.PreviewingText && !panel.Reading && panel.FirstArea!.IsVisible && inline==null,"72 hover overlays without copy or opening viewer");
        var hit=panel.FirstArea!.TranslatePoint(new W.Point(panel.FirstArea.ActualWidth/2,panel.FirstArea.ActualHeight/2),panel);
        Check(hit.Y>55 && hit.Y<180 && hit.X>55 && hit.X<300,"72 overlay aligned with preview");
        panel.FirstArea.RaiseEvent(new W.RoutedEventArgs(C.Primitives.ButtonBase.ClickEvent));
        Check(!panel.PreviewingText && inline==result.Areas[0].Text && app.Shelf.IsVisible,"72 inline click copies then clears preview");
        panel.Pin.RaiseEvent(new W.RoutedEventArgs(C.Primitives.ButtonBase.ClickEvent));
        var pinned=W.Application.Current.Windows.OfType<PinWindow>().Single();
        Capture(app.Shelf,root,"pinned72");
        Check(!panel.Pin.IsVisible && panel.TextKey.IsVisible,"72 text remains available when pinned");
        panel.SelectPhoto(1);Check(panel.Pin.IsVisible,"72 pin available for another photo");
        panel.SelectPhoto(0);Check(!panel.Pin.IsVisible,"72 returning to pinned file hides its pin");
        pinned.Close();
        loop=new W.Threading.DispatcherFrame();watch.Restart();timer.Start();W.Threading.Dispatcher.PushFrame(loop);timer.Stop();
        HoverText();
        panel.TextKey.RaiseEvent(new W.RoutedEventArgs(C.Primitives.ButtonBase.ClickEvent));
        Check(panel.Reading && panel.FirstArea!=null,"71 enter local reader");
        Capture(app.Shelf,root,"reader71");
        panel.CopyText=_=>throw new InvalidOperationException("clipboard busy");
        panel.FirstArea!.RaiseEvent(new W.RoutedEventArgs(C.Primitives.ButtonBase.ClickEvent));
        Check(panel.Reading && !panel.PreviewingText,"72 failed copy keeps reader available");
        string? chosen=null;panel.CopyText=s=>chosen=s;
        panel.FirstArea!.RaiseEvent(new W.RoutedEventArgs(C.Primitives.ButtonBase.ClickEvent));
        Check(chosen==result.Areas[0].Text && chosen!=string.Join(" ",result.Areas.Select(x=>x.Text)),"71 click copies only one block");
        Check(!panel.Reading && panel.FirstArea==null && app.Shelf.IsVisible,"72 successful copy closes reader only");
        panel.SelectPhoto(1);
        Check(!panel.Reading && !panel.TextKey.IsVisible,"71 stale result cleared");
        app.Shelf.AddText("OCR focus test",words);
        app.Shelf.Hide();
        tip.Push(new(Kind.Text,"已複製辨識文字","OCR focus test",null,("查看文字",app.Shelf.OpenFromTip)));
        SimulateCaptureHotkey();
        tip.PrimaryButton!.RaiseEvent(new W.RoutedEventArgs(C.Primitives.ButtonBase.ClickEvent));
        Idle();
        Check(Desktop.GetForegroundWindow()==new W.Interop.WindowInteropHelper(app.Shelf).Handle &&
            W.Input.Keyboard.FocusedElement is C.TextBox {Text:"OCR focus test"},"72 OCR notification focuses text field");
        app.Shelf.Exiting=true;app.Shelf.Close();
        var blank=new Storage(Path.Combine(root,"blank71"));
        using(var white=new Bitmap(300,130))
        {
            using(var g=Graphics.FromImage(white))g.Clear(Color.White);
            string empty=blank.Add(white);
            Check(System.Threading.Tasks.Task.Run(()=>Images.ScanPhoto(empty)).GetAwaiter().GetResult().Areas.Length==0,"71 no text regions for blank picture");
        }
        var clicked=new Storage(Path.Combine(root,"preview73"));
        clicked.Write(fresh);
        using(var preview=new Controller(clicked,()=>{}))
        {
            preview.Output(sample,Mode.Region,"test");
            clicked.Add(other);
            SimulateCaptureHotkey();
            preview.TipWindow!.PreviewButton!.RaiseEvent(new W.RoutedEventArgs(C.Primitives.ButtonBase.ClickEvent));
            Idle();
            Check(preview.Shelf.IsActive && preview.Shelf.Latest?.IsKeyboardFocused==true &&
                ((ShelfPanel)preview.Shelf.Content).Selected==1 && !W.Application.Current.Windows.OfType<Editor>().Any(w=>w.IsVisible),
                "73 clicking the picture focuses its original capture even with newer history");
            Capture(preview.Shelf,root,"target73");
            preview.Shelf.Exiting=true;preview.Shelf.Close();
        }
        var retryStore=new Storage(Path.Combine(root,"failure70"));
        var config=Preferences.Fresh();
        config.Folder=Path.Combine(root,"blocked70");
        File.WriteAllText(config.Folder,"blocked");
        config.For(Mode.Region).Copy=false;
        config.For(Mode.Region).Save=true;
        retryStore.Write(config);
        using(var retry=new Controller(retryStore,()=>{}))
        {
            Check(!retry.Output(sample,Mode.Region,"test") && retry.TipWindow?.Current is {Warning:true,Title:"已加入歷史，存檔失敗"},"70 partial save failure prompts retry");
            Capture(retry.TipWindow!,root,"retry70");
            File.Delete(config.Folder);
            retry.TipWindow!.Current!.First.Run();
            Check(Directory.GetFiles(config.Folder).Length==1 && retryStore.History().Length==1 && retry.TipWindow.Current?.Title=="已儲存圖片","70 retry exports without duplicating history");
            Capture(retry.TipWindow,root,"saved70");
            retryStore.AddVersion(other,retryStore.History()[0]);
            SimulateCaptureHotkey();
            retry.TipWindow.PreviewButton!.RaiseEvent(new W.RoutedEventArgs(C.Primitives.ButtonBase.ClickEvent));
            Idle();
            Check(retry.Shelf.IsActive && ((ShelfPanel)retry.Shelf.Content).Selected==1,"73 saved preview selects original under grouped edits after retry");
            retry.Shelf.Exiting=true;retry.Shelf.Close();
        }
        var privatePrefs=fresh.Clone();privatePrefs.PrivateTips=true;
        var hiddenTip=new CaptureTip(privatePrefs,()=>{});
        hiddenTip.Push(new(Kind.Text,"已複製辨識文字","PRIVATE-123",null,("查看文字",()=>{})));
        Capture(hiddenTip,root,"private70");
        Check(!W.Markup.XamlWriter.Save(hiddenTip.Content).Contains("PRIVATE-123"),"70 private notice omits text");hiddenTip.Close();
        fresh.TipsSeen=0;
        var example=new CaptureTip(fresh,()=>{});
        using var img=new Bitmap(W.Application.GetResourceStream(new Uri("pack://application:,,,/PixelGrab;component/ShelfSample.png")).Stream);
        using var scenic=img.Clone(new Rectangle(0,0,810,365),img.PixelFormat);
        example.Push(new(Kind.Photo,"已複製截圖","810 × 365  ·  Ctrl + V 貼上",null,("編輯",()=>{}),("另存",()=>{}),Controller.Mini(scenic)));
        Capture(example,root,"photo70");
        example.Push(new(Kind.Color,"已複製色碼","#486F48",null,("複製 RGB",()=>{}),("收藏",()=>{}),Swatch:UI.Brush("#486F48")));
        Capture(example,root,"color70");
        example.Push(new(Kind.Gif,"已儲存 GIF","8.3 秒  ·  1.24 MB",null,("剪輯",()=>{}),("開啟位置",()=>{}),Controller.Mini(scenic)));
        Capture(example,root,"gif70");
        Check(example.Count==1 && fresh.TipsSeen==3,"70 distinct types and hint limit");
        example.Close();
    }
}
