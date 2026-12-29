using System;
using System.IO;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Drawing.Imaging;
using PixelGrab;
using W=System.Windows;
using C=System.Windows.Controls;
using System.Windows.Media.Imaging;

internal static partial class Checks
{
    static void CheckStudio(string root,bool desktop)
    {
        var folder=Directory.CreateDirectory(Path.Combine(root,"studio")).FullName;
        var store=new Storage(folder);
        var prefs=new Preferences {Folder=folder};
        var lib=new Library(store);
        var src=Path.Combine(folder,"demo.gif");
        var noise=Path.Combine(folder,"noise.gif");
        var random=new Random(7);
        using(var f=File.Create(noise))
        using(var bitmap=new Bitmap(333,240))
        {
            var writer=new GifWriter(f,3,true);
            for(int y=0;y<240;y++)for(int x=0;x<333;x++)bitmap.SetPixel(x,y,Color.FromArgb(random.Next(16777216)));
            writer.Add(bitmap,0); writer.Finish(150);
        }
        using(var frames=new GifSource(noise))
        using(var bitmap=frames.Frame(0))
        {
            Check(frames.Loops==3 && frames.Duration==150 && bitmap.GetPixel(310,230).A==255,"128 colour GIF LZW dictionary reset and loop count");
        }
        using(var asset=W.Application.GetResourceStream(new Uri("pack://application:,,,/PixelGrab;component/ShelfSample.png")).Stream)
        using(var art=new Bitmap(asset))
        using(var backdrop=art.Clone(new Rectangle(0,0,810,365),PixelFormat.Format32bppArgb))
        using(var f=File.Create(src))
        {
            var writer=new GifWriter(f);
            for(int i=0;i<18;i++)
            {
                using var frame=(Bitmap)backdrop.Clone();
                using(var g=Graphics.FromImage(frame))
                {
                    g.FillEllipse(Brushes.Black,25+i*32,80,46,46);
                    g.FillEllipse(Brushes.Gold,28+i*32,83,40,40);
                    g.FillRectangle(Brushes.Red,40+i*32,99,14,9);
                }
                writer.Add(frame,i*100);
                if(i==3)writer.Add(frame,350);
            }
            writer.Finish(1900);
            Check(writer.Written==18,"merge duplicate without dropping elapsed time");
            for(int i=0;i<10;i++)store.Add(backdrop);
        }
        using(var f=File.OpenRead(src))
        {
            var decoder=new GifBitmapDecoder(f,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
            Check(decoder.Frames[1].PixelWidth<100 && decoder.Frames[1].PixelHeight<60,"localized GIF patch encoded");
        }
        using(var frames=new GifSource(src))
        {
            using var end=frames.Frame(17);
            using var middle=frames.Frame(8);
            using var first=frames.Frame(0);
            Check(frames.Duration==1900 && frames.Loops==0 && frames.Delay(17)==200,"duration and infinite playback");
            Check(end.GetPixel(586,100).R==255 && middle.GetPixel(298,100).R==255 && first.GetPixel(42,100).R==255,"seek forward and backward across GIF deltas");
            Check(end.GetPixel(42,100).G>30,"motion erases previous pixels");
        }
        var clip=lib.Add(Kind.Gif,src,false);
        using(var movie=new Movie(src))
        {
            Check(movie.At(299)==2 && movie.At(300)==3 && movie.At(1900)==17,"time-to-frame mapping");
            var original=movie.State;
            movie.Replace(3,5,[]);
            Check(movie.Count==15 && movie.State.Cells[3].Frame==6,"delete middle range");
            movie.Move(0,1,15);
            Check(movie.State.Cells[13].Frame==0,"reorder clip");
            movie.History(false);movie.History(false);
            Check(movie.State==original,"undo timeline changes");
            movie.History(true); Check(movie.Count==15,"redo cut");
            movie.Import(noise,2);
            movie.Import(store.History()[0],0);
            using(var still=movie.Render(0)) Check(movie.Count==17 && still.Size==movie.State.Size,"mix external GIF and photo");
            movie.ApplyRecipe([new EditorDocument.Mark(Tool.Mask,[new(8,8),new(50,50)],Color.Black,4)],1,2);
            using(var marked=movie.Render(1))
            using(var plain=movie.Render(0))
                Check(marked.GetPixel(25,25).R==0 && plain.GetPixel(25,25).R!=0,"timed redaction only affects selected frames");
            movie.ApplyRecipe([new EditorDocument.Transform(new Rectangle(4,4,440,220),new Size(440,220),false)],0,movie.Count-1);
            Check(movie.State.Size.Width==440,"crop recipe applies to whole movie");
            var outFile=Path.Combine(folder,"export.gif");
            using(var dst=File.Create(outFile))
            {
                var info=movie.Export(dst,new(320,0,1,1000000,false),CancellationToken.None);
                Check(info.Width==320 && info.Bytes<=1000000,"verified export budget");
            }
            using var exported=new GifSource(outFile);
            Check(exported.Loops==1 && exported.Size==new Size(320,160) && exported.Duration==movie.Duration,"edited output decodes at requested size and time");
            using var impossible=new MemoryStream();
            bool failed=false;
            try {movie.Export(impossible,new(320,0,0,64,false),CancellationToken.None);}catch(IOException){failed=true;}
            Check(failed,"impossible budget returns failure");
            var options=new GifExportDialog(movie);Capture(options,root,"export40");options.Close();
        }
        var guide=new RecordingOptions{ Last=new Rectangle(-240,33,222,111), Fps=15 };
        store.Write(new Preferences { Recording=guide });
        Check(store.Read().Recording.Last==guide.Last && store.Read().Recording.Fps==15,"negative monitor coordinates and GIF options persist");
        var longGif=Path.Combine(folder,"long.gif");
        using(var stream=File.Create(longGif))
        using(var patch=new Bitmap(150,92))
        {
            var gif=new GifWriter(stream);
            using var g=Graphics.FromImage(patch);
            for(int i=0;i<190;i++)
            {
                g.Clear(Color.White);g.FillRectangle(Brushes.Red,i%135,5,8,10);gif.Add(patch,i*100);
            }
            gif.Finish(19000);
        }
        using(var indexed=new GifSource(longGif))
        {
            foreach(int i in new[]{0,64,72,115,172,78,164,65})
            {
                using var bmp=indexed.Frame(i);
                Check(bmp.GetPixel(i%135+2,7).G<20 && bmp.GetPixel((i+40)%135+2,7).G>220,"random seek restores delta frame "+i);
            }
        }
        using(var fx=new Movie(src,[new(0,100,150,1),new(50,101,150,0)]))
        {
            fx.Change(fx.State with {Pointer=true,Clicks=true,Highlight=true});
            using var pointer=fx.Render(0);
            Check(fx.Count==19 && fx.Duration==1900,"mouse events split still frames without changing duration");
            fx.LayerRange(new("zoom",[],new Rectangle(50,50,100,100)),0,1);
            using var magnified=fx.Render(1);
            Check(magnified.Size==fx.State.Size,"timed zoom and cursor preserve canvas");
        }
        var setup=new RecordingSetup(new RecordingOptions{Last=new(55,30,810,365)},()=>{},true);
        Capture(setup,root,"record40");setup.Close();
        for(int i=0;i<34;i++)lib.Add(Kind.Color,Swatches.Hex(Color.FromArgb(65,110+i,88)),false);
        lib.Favorite(lib.List(Kind.Color)[0],false);
        var text=lib.Add(Kind.Text,"PixelGrab  |  擷取工具\n保留 10 張圖片，分開保存色票。",false);
        Check(lib.List(Kind.Color).Length==30 && lib.List(Kind.Photo).Length==10 && lib.List(Kind.Stars).Length==1,"independent history caps and stars");
        Check(new Library(store).List(Kind.Text).Length==0,"private OCR never persists by default");
        lib.Save(true);
        Check(new Library(store).List(Kind.Text)[0].Value==text.Value,"OCR opt-in persistence");
        Check(Swatches.Clean("Ａ　Ｂ",3)=="A B" && Swatches.Clean("abc\n\ndef",1)=="abc def","OCR cleanup");
        Check(Swatches.Format(Color.Red,4)=="hsl(0, 100%, 50%)" && Swatches.Format(Color.Red,0)=="#FF0000","color formats");
        prefs.SaveOcr=true;
        var shelf=new Shelf(store,prefs,_=>{},()=>{},_=>{});
        Capture(shelf,root,"text40");
        var panel=(ShelfPanel)shelf.Content;
        panel.SelectPhoto(1);Capture(shelf,root,"color40");
        lib.Add(Kind.Gif,src,true);
        shelf.Exiting=true;shelf.Close();
        shelf=new Shelf(store,prefs,_=>{},()=>{},_=>{});
        Capture(shelf,root,"gif40");
        Check(shelf.Latest?.Content is GifPlayer,"GIF player is the selected preview");
        var commands=shelf.Latest!.ContextMenu.Items.OfType<C.MenuItem>().Select(c=>c.Header as string);
        Check(commands.Contains("開啟檔案") && commands.Contains("開啟檔案位置"),"GIF file and Explorer actions");
        var edit=new GifEditor(clip,prefs,store,_=>{});
        if(desktop)
        {
            shelf.Left=-15000; shelf.Top=-15000;
            shelf.Show(); shelf.Dispatcher.Invoke(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            var gifTip=new CaptureTip(prefs,shelf.OpenFromTip);
            gifTip.Push(new(Kind.Gif,"已儲存 GIF","test",null,("剪輯",()=>shelf.EditGif(clip))));
            SimulateCaptureHotkey();
            gifTip.PrimaryButton!.RaiseEvent(new W.RoutedEventArgs(C.Primitives.ButtonBase.ClickEvent));
            shelf.Dispatcher.Invoke(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            var fromTip=W.Application.Current.Windows.OfType<GifEditor>().Single(x=>x.IsVisible);
            Check(fromTip.IsKeyboardFocusWithin && Desktop.GetForegroundWindow()==new W.Interop.WindowInteropHelper(fromTip).Handle &&
                W.Input.Keyboard.FocusedElement is C.Grid,"72 GIF notification activates editing stage");
            fromTip.Close();gifTip.Close();
            shelf.Hide();shelf.Show();
            var playback=(GifPlayer)shelf.Latest!.Content;
            Check(playback.Playing,"visible GIF starts playback");
            shelf.Hide();Check(!playback.Playing,"hiding shelf stops playback clock");
            shelf.Show(); ((ShelfPanel)shelf.Content).SelectPhoto(1);
            Check(!playback.Playing && shelf.Latest!.Content is C.DockPanel,"changing selection releases previous animation");
            shelf.Hide();
            edit.Left=-15000; edit.Top=-15000; edit.WindowStartupLocation=W.WindowStartupLocation.Manual;
            edit.ShowActivated=false; edit.ShowInTaskbar=false; edit.Show();
            var loop=new System.Windows.Threading.DispatcherFrame();
            var timer=new System.Windows.Threading.DispatcherTimer {Interval=TimeSpan.FromMilliseconds(660)};
            timer.Tick+=(_,_)=>loop.Continue=false;
            timer.Start();System.Windows.Threading.Dispatcher.PushFrame(loop);timer.Stop();
            CaptureFrame(root,edit,"studio-window");
            var rows=((C.DockPanel)edit.Content).Children.OfType<C.WrapPanel>().ToArray();
            var expand=rows[0].Children.OfType<C.Button>().Single(button=>button.Content as string=="更多工具 ▾");
            Check(rows[1].Visibility==W.Visibility.Collapsed,"GIF secondary tools hidden at launch");
            expand.RaiseEvent(new W.RoutedEventArgs(C.Primitives.ButtonBase.ClickEvent));
            edit.UpdateLayout();
            Check(rows[1].IsVisible && rows[1].Children.OfType<C.Button>().Count()>=10,"GIF extended tools accessible");
            CaptureFrame(root,edit,"studio-tools50");
            expand.RaiseEvent(new W.RoutedEventArgs(C.Primitives.ButtonBase.ClickEvent));
            var film=((C.DockPanel)edit.Content).Children.OfType<C.Grid>().First();
            Check(((C.Primitives.UniformGrid)film.Children[0]).Children.OfType<C.Image>().Any(c=>c.Source!=null),"background filmstrip renders");
            var area=System.Windows.Forms.Screen.PrimaryScreen!.WorkingArea;
            var region=new Rectangle(area.Left+90,area.Top+110,320,170);
            using var border=new CaptureOutline(region);
            border.Paint(Color.Crimson);
            Check(border.Bounds.Length==4 && border.Bounds.All(b=>!b.IntersectsWith(region)),"four native strips remain outside recorded pixels");
            border.Paint(Color.DarkOrange);
            var picks=new RecordingSetup(prefs.Recording,()=>{},true) { WindowStartupLocation=W.WindowStartupLocation.Manual, Left=-15000, Top=-15000,ShowActivated=false,ShowInTaskbar=false };
            picks.Show();picks.UpdateLayout();CaptureFrame(root,picks,"setup-window");picks.Close();
            var pin=new PinWindow(store.History()[0]){WindowStartupLocation=W.WindowStartupLocation.Manual,Left=-15000};
            pin.Show();pin.Pass(true);
            Check(PinWindow.Any && pin.Transparent && pin.Topmost && !pin.ShowActivated,"V60 pin click through without activation");
            using(var tray=new System.Windows.Forms.ContextMenuStrip())
            {
                var group=(System.Windows.Forms.ToolStripMenuItem)PinWindow.Commands(tray);
                group.DropDownItems[0].PerformClick();
                Check(!pin.Transparent,"V60 pin rescue from tray");
                group.DropDownItems[1].PerformClick();
                Check(!PinWindow.Any,"V60 close pins");
            }
            var bar=new MonitorBar(region,"停止儲存",_=>{});
            bar.Show();bar.UpdateLayout();
            Check(Desktop.GetWindowRect(new W.Interop.WindowInteropHelper(bar).Handle,out var r) && !region.IntersectsWith(r.Bounds),"recording toolbar outside target");
            bar.Message="● REC  00:12.3   2.4 MB";
            bar.UpdateLayout();
            Capture(bar,root,"record46");
            bar.Finish(false);
            var isolated=new Storage(Path.Combine(folder,"repeat46"));
            var output=Path.Combine(isolated.Root,"result");
            var options=new Preferences { Delay=10, Folder=output,Recording=new RecordingOptions {Last=region,Countdown=10} };
            isolated.Write(options);
            Check(options.Recording.CanRepeat(System.Windows.Forms.SystemInformation.VirtualScreen)
                && !options.Recording.CanRepeat(new Rectangle(0,0,8,8)),"invalid repeat area falls back to selection");
            int count=0;
            var clock=new System.Diagnostics.Stopwatch();
            using var controller=new Controller(isolated,()=>{}) {GrabFrame=(rect,cursor)=>{
                if(rect!=region)throw new InvalidOperationException("incorrect repeat bounds");
                clock.Stop();
                Interlocked.Increment(ref count);
                return new Bitmap(rect.Width,rect.Height);
            }};
            void Until(Func<bool> ready)
            {
                var frame=new System.Windows.Threading.DispatcherFrame();
                var limit=System.Diagnostics.Stopwatch.StartNew();
                var tick=new System.Windows.Threading.DispatcherTimer {Interval=TimeSpan.FromMilliseconds(10)};
                tick.Tick+=(_,_)=>{if(ready()||limit.ElapsedMilliseconds>4000) frame.Continue=false;};
                tick.Start(); System.Windows.Threading.Dispatcher.PushFrame(frame); tick.Stop();
            }
            clock.Start();
            controller.Run(Mode.RepeatGif);
            Until(()=>Volatile.Read(ref count)>0);
            Check(!controller.ExitForMaintenance() && controller.Recording,"74 maintenance cannot interrupt GIF recording");
            Console.WriteLine($"Repeat to synthetic grab {clock.ElapsedMilliseconds} ms");
            Check(count>0 && clock.ElapsedMilliseconds<4000,"repeat bypasses both countdown and screenshot delay");
            controller.Run(Mode.RepeatGif);
            Until(()=>!controller.Recording);
            Check(!controller.Recording && Directory.GetFiles(output,"*.gif").Length==1,"repeat shortcut stops and saves exactly once");
            controller.Shelf.Hide();
            count=0;
            controller.Run(Mode.RepeatGif);
            Until(()=>Volatile.Read(ref count)>0);
            var cancel=W.Application.Current.Windows.OfType<MonitorBar>().Single();
            Until(()=>Volatile.Read(ref count)>1);
            SendMessage(new W.Interop.WindowInteropHelper(cancel).Handle,0x312,89,0);
            Until(()=>!controller.Recording);
            Check(!controller.Recording && Directory.GetFiles(output).Length==1,"Esc discards second recording without temp files");
            var recover=W.Application.Current.Windows.OfType<W.Window>().Select(w=>w.Content).OfType<C.Button>().SingleOrDefault(b=>b.Content?.ToString()?.Contains("復原 GIF")==true);
            Check(recover!=null,"V60 brief GIF recovery available");
            if(recover!=null)
            {
                recover.RaiseEvent(new W.RoutedEventArgs(C.Primitives.ButtonBase.ClickEvent));
                var restored=Directory.GetFiles(output,"*.gif");
                Check(restored.Length==2,"V60 undo cancellation produces a second GIF only on demand");
                foreach(var file in restored){using var decoded=new GifSource(file);using var frame=decoded.Frame(0);Check(frame.Width>0,"V60 recovered GIF decodes");}
            }
            controller.Shelf.Exiting=true;controller.Shelf.Close();
        }
        Capture(edit,root,"movie40"); edit.Close();
        shelf.Exiting=true; shelf.Close();
        lib.Update(lib.List(Kind.Gif)[0],null,true);
        Check(File.Exists(src) && lib.List(Kind.Gif).Length==0,"removing history preserves GIF output");
        using(var full=new MemoryStream())
        using(var delta=new MemoryStream())
        using(var asset=W.Application.GetResourceStream(new Uri("pack://application:,,,/PixelGrab;component/ShelfSample.png")).Stream)
        using(var art=new Bitmap(asset))
        using(var backdrop=art.Clone(new Rectangle(0,0,810,365),PixelFormat.Format32bppArgb))
        {
            double Encode(Stream output,bool all)
            {
                var watch=System.Diagnostics.Stopwatch.StartNew();
                var writer=new GifWriter(output,fullFrames:all);
                for(int i=0;i<60;i++)
                {
                    using var shot=(Bitmap)backdrop.Clone();
                    using(var g=Graphics.FromImage(shot)) g.FillRectangle(Brushes.Magenta,30+10*i,40,25,25);
                    writer.Add(shot,i*100);
                }
                writer.Finish(6000);
                return watch.Elapsed.TotalMilliseconds;
            }
            var normal=Encode(full,true); var optimized=Encode(delta,false);
            Console.WriteLine($"GIF 810x365 / 60 frames: full {full.Length} bytes {normal:F0} ms, delta {delta.Length} bytes {optimized:F0} ms");
            Check(delta.Length<full.Length/3,"motion on static background saves space");
            string testFile=Path.Combine(folder,"moving.gif"); File.WriteAllBytes(testFile,delta.ToArray());
            using var sample=new GifSource(testFile);
            using var tail=sample.Frame(59);
            Check(tail.GetPixel(622,45).R>225 && tail.GetPixel(622,45).B>225,"motion persists to last frame");
        }
        var scratch=Path.Combine(folder,"cap-test.gif");
        int grabbed=0;
        var limitState=new RecordingState();
        var done=new TaskCompletionSource<bool>();
        using(var large=new Bitmap(1024,700))
        {
            var bits=large.LockBits(new Rectangle(Point.Empty,large.Size),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);
            var bytes=new byte[bits.Stride*large.Height];random.NextBytes(bytes);
            System.Runtime.InteropServices.Marshal.Copy(bytes,0,bits.Scan0,bytes.Length);large.UnlockBits(bits);
            using var zip=File.Create(scratch);
            Recorder.Record(zip,()=>
            {
                if(++grabbed>5)done.SetResult(true);
                large.RotateFlip(RotateFlipType.RotateNoneFlipX);
                return (Bitmap)large.Clone();
            },done.Task,new Progress<TimeSpan>(),new RecordingOptions { Limit=1,Fps=30, Width=850 },limitState);
        }
        using(var valid=new GifSource(scratch))
            Check(limitState.Limited && valid.Count>0 && new FileInfo(scratch).Length<=1000000,"recording file cap produces decodable GIF");
        var stopped=new TaskCompletionSource<bool>();
        var session=new RecordingState { Paused=true };
        int grabs=0;
        using var test=new MemoryStream();
        var run=Task.Run(()=>Recorder.Record(test,()=>{if(++grabs==2)stopped.SetResult(true);return new Bitmap(100,100);},stopped.Task,new Progress<TimeSpan>(),new RecordingOptions(),session));
        Thread.Sleep(140);Check(grabs==0,"pause does not capture frames");session.Paused=false;
        Check(run.Wait(3000) && grabs==2,"resume and finish");
    }
}
