using System.Drawing;
using System.Windows;
using System.Windows.Threading;
using System.Diagnostics;

namespace PixelGrab;

internal static class Program
{
    static int Trial()
    {
        var root=Path.Combine(Path.GetTempPath(),"PixelGrab-trial-"+Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            var app=new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
            UI.Init();
            using var controller=new Controller(new Storage(root),trial:true);
            app.DispatcherUnhandledException+=(_,e)=>{controller.Warn(e.Exception.Message);e.Handled=true;};
            app.Startup+=(_,_)=>{controller.Start(false,true);controller.Shelf.Closed+=(_,_)=>app.Shutdown();};
            return app.Run();
        }
        finally
        {
            try {Directory.Delete(root,true);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
    [STAThread]
    static int Main(string[] args)
    {
        if(args.Length==2 && args[0]=="--apply-update" && int.TryParse(args[1],out int owner))return Updates.Apply(owner);
        if (args.Contains("--verify"))
        {
            try
            {
                if(args.Contains("--verify-layout"))
                {
                    var runtime=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Resources","Runtime");
                    foreach(var file in Directory.GetFiles(runtime,"*.dll"))
                    {
                        var loaded=System.Reflection.Assembly.Load(System.Reflection.AssemblyName.GetAssemblyName(file));
                        if(!string.Equals(loaded.Location,file,StringComparison.OrdinalIgnoreCase))return 13;
                    }
                }
                var checkApp = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                UI.Init();
                Shutter.Load();
                using var icon = Icon.ExtractAssociatedIcon(F.Application.ExecutablePath!);
                using var test = new Bitmap(16, 16);
                return icon != null && Images.Source(test).PixelWidth == 16 &&
                    new Preferences().Clone().Quality == 93 &&
                    Windows.Media.Ocr.OcrEngine.MaxImageDimension > 0 ? 0 : 11;
            }
            catch { return 12; }
        }
        if(args.Contains("--first-run-test"))return Trial();
        bool atLogin = args.Contains(LoginStartup.Argument, StringComparer.OrdinalIgnoreCase);
        try
        {
            using var instance=Instance.Start(atLogin,F.Application.ExecutablePath);
            if(instance==null)return 0;
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            if (!atLogin) UI.Init();
            using var controller = new Controller(new Storage(Storage.DefaultRoot));
            instance.ExitRequested=controller.ExitForMaintenance;
            app.DispatcherUnhandledException += (_, e) => { controller.Warn(e.Exception.Message); e.Handled = true; };
            app.Startup += (_, _) =>{
                controller.Start(atLogin, guide: !atLogin, manualLaunch: !args.Contains("--updated"));
                controller.StartUpdates();
            };
            return app.Run();
        }
        catch (Exception ex) { UI.Error(ex.Message); return 1; }
    }
}

internal static class Shutter
{
    // Keep the stream and player alive while Play() completes asynchronously.
    static readonly Lazy<System.Media.SoundPlayer> player = new(() =>
    {
        var stream = typeof(Shutter).Assembly.GetManifestResourceStream("PixelGrab.Capture.wav")
            ?? throw new FileNotFoundException(L.T("找不到快門音效。"));
        var sound = new System.Media.SoundPlayer(stream);
        sound.Load();
        return sound;
    });
    internal static void Load() => _ = player.Value;
    public static void Play() => player.Value.Play();
}

internal sealed partial class Controller : IDisposable
{
    readonly Storage store;
    readonly Action playShutter;
    Preferences p;
    readonly Bindings keys = new();
    readonly PrintScreenControl printScreen;
    PrintScreenWizard? wizard;
    readonly F.NotifyIcon tray;
    readonly DispatcherTimer saveTimer = new() { Interval = TimeSpan.FromMilliseconds(400) };
    Shelf? shelf;
    internal bool HasShelf => shelf != null;
    public Shelf Shelf => shelf ??= new Shelf(store, p, Run, OpenSettings,
        _ => { saveTimer.Stop(); saveTimer.Start(); }, () => ShowSettings(true), deferHistory: true, help: OpenHelp, needsHelp: ()=>printScreen.NeedsHelp, hint: () => Notice(L.T("PixelGrab 仍在右下角待命。點系統匣圖示可再開啟小窗。")));
    Settings? settings;
    bool busy;
    string? lastVideo;
    readonly bool trial;
    LoginStartup Startup()=>trial?new LoginStartup(store.Root,Path.Combine(AppContext.BaseDirectory,"PixelGrab.exe")):LoginStartup.CurrentUser();
    public Controller(Storage store, Action? playShutter = null,bool trial=false)
    {
        this.store = store; p = store.Read();this.trial=trial;
        L.Use(p.Language);
        if(trial){p.Folder=Path.Combine(store.Root,L.T("測試輸出"));p.Keys.Clear();}
        store.Recognized=(text,image)=>PresentOther(Shelf.AddText(text,image),L.T("已辨識文字"),null);
        this.playShutter = playShutter ?? Shutter.Play;
        saveTimer.Tick += (_, _) => { saveTimer.Stop(); store.Write(p); };
        UI.ApplyPalette(p.PixelColor);
        tray = new F.NotifyIcon { Text = trial?L.T("PixelGrab  首次啟動測試"):"PixelGrab  "+Updates.Current, Icon = Icon.ExtractAssociatedIcon(F.Application.ExecutablePath!) ?? SystemIcons.Application };
        printScreen = new PrintScreenControl(store.Root, new WindowsPrintScreen(keys));
        printScreen.CaptureRequested += mode => Application.Current.Dispatcher.BeginInvoke(() => Run(mode));
        keys.PrintScreenPressed += source => printScreen.OnPressed(Desktop.OtherAppInForeground(), source);
        printScreen.TestFinished += text => Notice(text);
        tray.MouseClick += (_, e) => { if (e.Button == F.MouseButtons.Left) Run(Mode.History); };
        tray.BalloonTipClicked += (_, _) => { if (lastVideo != null && File.Exists(lastVideo)) UI.ShowFile(lastVideo); else Shelf.Reveal(); };
        keys.Fired += m => { if (recording!=null || settings?.IsActive != true) Application.Current.Dispatcher.BeginInvoke(() => Run(m)); };
        SetMenu();
    }
    internal bool ExitForMaintenance()
    {
        var app=Application.Current;
        if(updating || busy || shelf?.Combining==true || printScreen.Busy || app.Dispatcher.HasShutdownStarted ||
            app.Windows.OfType<Window>().Any(w=>w.IsVisible && w is not (PixelGrab.Shelf or CaptureTip or PinWindow)))return false;
        ExitApplication();
        return true;
    }
    void ExitApplication()
    {
        if(shelf!=null)shelf.Exiting=true;
        Application.Current.Shutdown();
    }
    internal F.ContextMenuStrip TrayMenu => tray.ContextMenuStrip!;
    void SetMenu()
    {
        var menu = new F.ContextMenuStrip { Renderer = new TrayRenderer(), ShowImageMargin = false };
        menu.Items.Add(L.T("開啟 PixelGrab"),null,(_,_)=> { if(!busy) Shelf.Reveal(); });
        menu.Items.Add(new F.ToolStripSeparator());
        void Add(string label, Mode mode)
        {
            var item=new F.ToolStripMenuItem(label) {ShortcutKeyDisplayString=p.Keys.GetValueOrDefault(mode,"")};
            item.Click+=(_,_)=>Run(mode); menu.Items.Add(item);
        }
        Add(L.T("截圖"),Mode.Region);
        Add(L.T("錄製 GIF"),Mode.Gif);
        menu.Items.Add(new F.ToolStripSeparator());
        menu.Items.Add(L.T("開啟輸出資料夾"), null, (_, _) => { try { UI.OpenFolder(p.Folder); } catch (Exception e) { Warn(e.Message); } });
        var privacy=new F.ToolStripMenuItem(p.PrivateTips?L.T("隱私模式  ✓"):L.T("隱私模式")){Checked=p.PrivateTips};
        privacy.Click+=(_,_)=>{
            ClearTip();p.PrivateTips=privacy.Checked=!p.PrivateTips;
            privacy.Text=p.PrivateTips?L.T("隱私模式  ✓"):L.T("隱私模式");
            saveTimer.Stop();saveTimer.Start();
        };
        menu.Items.Add(privacy);
        if(available!=null)menu.Items.Add(L.T("更新至 ")+available.version+"…",null,(_,_)=>CheckUpdate(true));
        menu.Items.Add(L.T("設定…"), null, (_, _) => OpenSettings());
        menu.Items.Add(new F.ToolStripSeparator());
        menu.Items.Add(trial?L.T("結束首次啟動測試"):L.T("結束 PixelGrab"), null, (_, _) =>
        {
            if(updating){Warn(L.T("正在更新，請稍候。"));return;}
            if(shelf?.Combining==true){Warn(L.T("請等圖片處理完成。"));return;}
            if (busy) { Warn(L.T("請先完成擷取，或按 Esc 取消。")); return; }
            if (printScreen.Busy) { Warn(L.T("正在處理 Print Screen，請稍後再結束。")); return; }
            foreach (var editor in Application.Current.Windows.OfType<Window>().Where(w => w.IsVisible && w is Editor or GifEditor).ToArray())
            {
                editor.Close();
                if (editor.IsVisible) return;
            }
            ExitApplication();
        });
        F.ToolStripItem? rescue=null;
        menu.Opening+=(_,_)=>{
            if(rescue!=null){menu.Items.Remove(rescue);rescue.Dispose();rescue=null;}
            if(PinWindow.Any)rescue=PinWindow.Commands(menu);
        };
        var old = tray.ContextMenuStrip; tray.ContextMenuStrip = menu; old?.Dispose();
    }
    void CheckStartupLocation()
    {
        try
        {
            var startup=Startup();
            if (startup.RepairOnLaunch((oldPath,newPath)=>MessageBox.Show(
                L.F("登入 Windows 時要改用目前的 PixelGrab 嗎？\n\n原本的位置\n{0}\n\n目前的位置\n{1}",oldPath,newPath),
                L.T("開機自動啟動"),MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes))
                Notice(L.T("已更新開機啟動捷徑。下次登入時會從目前的位置啟動 PixelGrab。"));
        }
        catch (Exception ex) { Warn(L.T("無法更新登入啟動設定。")+ex.Message); }
    }

    public async void Start(bool atLogin, bool guide = false, bool manualLaunch = false)
    {
        bool enablePrint = false;
        bool firstRun = guide && !atLogin && store.FirstRun;
        if (firstRun)
        {
            var welcome = new Welcome(p, Startup(), next => { store.Write(next); p = next; });
            if(trial)
            {
                welcome.Title=L.T("首次啟動測試  ·  不接管快捷鍵或登入啟動");
                welcome.Print.Content=L.T("模擬 Print Screen（不改系統）");
                welcome.Login.Content=L.T("模擬登入啟動（不改系統）");
            }
            if (welcome.ShowDialog() == true) enablePrint = welcome.Print.IsChecked == true;
            else store.Write(p);
        }
        if(trial)
        {
            Shelf.Reveal();
            Shelf.Exiting=true;
            Shelf.TrialLabel();
            return;
        }
        tray.Visible = true;
        if (manualLaunch && !atLogin && !firstRun) CheckStartupLocation();
        var before=(p.Keys.GetValueOrDefault(Mode.Gif,""),p.Keys.GetValueOrDefault(Mode.RepeatGif,""));
        string error = keys.Apply(p,true);
        if(before!=(p.Keys.GetValueOrDefault(Mode.Gif,""),p.Keys.GetValueOrDefault(Mode.RepeatGif,"")))
        {
            SetMenu();
            if(error.Length==0) Notice(L.F("GIF 快捷鍵衝突，改用 {0} 框選、{1} 原地重錄。", p.Keys[Mode.Gif], p.Keys[Mode.RepeatGif]));
        }
        p.GifDefaults=false;
        if (!atLogin) Shelf.Reveal();
        else _ = Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(UI.Init));
        if (error.Length > 0) Warn(L.T("快捷鍵無法使用，請至設定變更。") + error);
        try
        {
            if (enablePrint) await printScreen.TakeAsync(Mode.Region);
            else await printScreen.StartAsync();
            if (!printScreen.Ready && printScreen.Message != "") Notice(printScreen.Message);
        }
        catch (Exception ex) { Warn("Print Screen　" + ex.Message); if (!atLogin) OpenHelp(); }
    }
    void OpenHelp() { OpenWizard(); wizard?.Troubleshoot(); }
    void OpenWizard()
    {
        if(trial){NoticeTrial();return;}
        if (wizard != null)
        {
            if (!wizard.IsVisible) wizard.Show();
            if (wizard.WindowState == WindowState.Minimized) wizard.WindowState = WindowState.Normal;
            wizard.Activate();
            return;
        }
        wizard = new PrintScreenWizard(printScreen);
        wizard.Closed += (_, _) => wizard = null;
        wizard.Show();
    }
    void NoticeTrial()=>MessageBox.Show(L.T("首次啟動測試不會接管鍵盤。請按小窗的「截圖」體驗。"));
    void OpenSettings() => ShowSettings(false);
    void ShowSettings(bool appearance)
    {
        if (settings != null)
        {
            if (appearance) settings.ShowAppearance();
            if (!settings.IsVisible) settings.Show();
            if (settings.WindowState == WindowState.Minimized) settings.WindowState = WindowState.Normal;
            settings.Activate();
            return;
        }
        var startup = Startup();
        bool beforePrivacy=p.PrivateTips;
        settings = new Settings(p, next =>
        {
            string failed = trial?"":keys.Apply(next,next.GifDefaults);
            next.GifDefaults=false;
            if (failed != "") { keys.Apply(p); return L.T("快捷鍵衝突或無效，未套用。") + failed; }
            if(settings?.RecordingEdited!=true) next.Recording=p.Recording;
            else next.Recording.Last=p.Recording.Last;
            next.ColorFormat=p.ColorFormat;next.TipsSeen=p.TipsSeen;
            if(beforePrivacy!=p.PrivateTips)next.PrivateTips=p.PrivateTips;
            next.PreviewHeight = p.PreviewHeight; next.CompactHeight = p.CompactHeight;
            next.TrayHintSeen = p.TrayHintSeen; next.Compact = p.Compact; next.X = p.X; next.Y = p.Y; next.Width = p.Width; next.Height = p.Height;
            try { startup.Save(() => store.Write(next)); }
            catch (Exception ex) { if(!trial)keys.Apply(p); return ex.Message; }
            ClearTip();p = next;
            L.Use(p.Language);
            if (shelf != null) shelf.Apply(p); else UI.ApplyPalette(p.PixelColor);
            SetMenu(); return "";
        }, OpenWizard, startup,trial?null:()=>CheckUpdate(true));
        if (appearance) settings.ShowAppearance();
        settings.Closed += (_, _) => settings = null; settings.Show();
    }
    public void Warn(string text) => Notice(text, true);
    void Notice(string text, bool warn = false, string? video = null)
    {
        lastVideo = video;
        tray.ShowBalloonTip(3000, warn ? L.T("PixelGrab  ·  注意") : "PixelGrab", text.Substring(0, Math.Min(text.Length, 230)), warn ? F.ToolTipIcon.Warning : F.ToolTipIcon.Info);
    }
    RecordingState? recording;
    Window? undoGif;
    internal void OfferRecovery(FileStream stream,string source,MouseSample[] points)
    {
        undoGif?.Close();
        var popup=undoGif=new Window {ShowActivated=false,Topmost=true,ShowInTaskbar=false,
            WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,Background=UI.Skin.Paper,
            Width=260,Height=52,Left=SystemParameters.WorkArea.Right-278,Top=SystemParameters.WorkArea.Bottom-76};
        var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
        int left=8;
        var button=UI.Btn(L.T("已取消錄製   ·   復原 GIF（8）"),()=>{
            stream.Position=0;
            var file=Storage.Export(p,source,Mode.Gif,"gif",dst=>stream.CopyTo(dst));
            popup.Close();PresentOther(Shelf.AddGif(file,points.Length==0?null:points),L.T("已復原 GIF"),null);
        },true);
        popup.Content=button;
        popup.Closed+=(_,_)=>{timer.Stop();stream.Dispose();undoGif=null;};
        timer.Tick+=(_,_)=>{if(--left<=0)popup.Close();else button.Content=L.F("已取消錄製   ·   復原 GIF（{0}）", left);};
        popup.Show();timer.Start();
    }
    internal Func<Rectangle,bool,Bitmap> GrabFrame { get; init; } = Desktop.Grab;
    internal bool Recording => recording!=null;
    bool preparingRegion;
    D.Point? pendingScreen;
    Selection? regionOverlay;
    Rectangle lastRegion,lastDesktop;
    internal void Run(Mode mode)
    {
        bool gif=mode is Mode.Gif or Mode.RepeatGif or Mode.PreciseGif;
        if(busy)
        {
            if(gif) recording?.Stop();
            else if(mode==Mode.Region)
            {
                var cursor=F.Cursor.Position;
                if(preparingRegion)pendingScreen??=cursor;
                else regionOverlay?.SelectScreen(F.Screen.FromPoint(cursor).Bounds);
            }
            return;
        }
        Capture(mode,gif);
    }
    async void Capture(Mode mode,bool gif)
    {
        bool precise=mode==Mode.PreciseGif, repeat=mode==Mode.RepeatGif;
        if(gif) mode=Mode.Gif;
        if (mode == Mode.History) { if (Shelf.IsVisible) Shelf.Hide(); else Shelf.Reveal(); return; }
        undoGif?.Close();
        busy = true;
        preparingRegion=mode==Mode.Region;
        bool wasVisible = shelf?.IsVisible == true;
        bool restore = wasVisible;
        bool openHome = false;
        wasOpen=wasVisible;TipWindow?.Suspend();
        shelf?.PrepareCapture();
        var hidden=PinWindow.Conceal(p.HidePins);
        Rectangle? selection=null;
        try
        {
            bool needApp=!gif || p.Organize=="依程式" || p.Pattern.Contains("{app}");
            string source = needApp?Desktop.ForegroundApp():"Desktop";
            // Hide the shelf as a fallback for screen drivers that ignore display affinity.
            if (wasVisible) Shelf.Hide();
            if (!gif && (p.Delay > 0 || wasVisible)) await Task.Delay(40 + p.Delay * 1000); else await Task.Yield();
            if(!gif || wasVisible || hidden.Length>0 || TipWindow?.Current!=null) DesktopFlush();
            if (source == "PixelGrab") source = Desktop.ForegroundApp();
            Rectangle bounds = F.SystemInformation.VirtualScreen;
            Rectangle target = bounds;
            // A fast second press may arrive before the frozen frame is ready.
            preparingRegion=false;
            if(pendingScreen.HasValue)mode=Mode.Screen;
            if (mode == Mode.Screen) target = F.Screen.FromPoint(pendingScreen??F.Cursor.Position).Bounds;
            if (mode is Mode.Screen or Mode.All)
            {
                using var snapshot = GrabFrame(target, p.Pointer);
                restore = false; Output(snapshot, mode, source,captured:target); return;
            }
            bool reuse=repeat && p.Recording.CanRepeat(bounds);
            if(reuse) target=p.Recording.Last;
            else
            using (var snap = GrabFrame(bounds, p.Pointer && mode != Mode.Color && mode != Mode.Gif))
            using (var overlay = new Selection(mode, snap, bounds, gif ? precise:p.Precise, p.Magnifier,
                mode==Mode.Gif ? L.T("下一步") : mode != Mode.Region ? L.T("確認截圖") : p.For(mode).Review ? L.T("進入編輯") : p.For(mode).Copy ? L.T("複製") : L.T("確認截圖")))
            {
                if(mode==Mode.Gif) overlay.PreviousArea=p.Recording.Last;
                if(mode==Mode.Region)
                {
                    regionOverlay=overlay;
                    if(lastDesktop==bounds)overlay.PreviousArea=lastRegion;
                    overlay.ScreenShortcut=printScreen.Ready && printScreen.Capture==Mode.Region
                        ? "PrtSc" : p.Keys.GetValueOrDefault(Mode.Region,"");
                }
                var chosen = await overlay.Choose();
                regionOverlay=null;
                if(overlay.HomeRequested) { openHome=true; restore=false; return; }
                if(overlay.SelectedScreen)mode=Mode.Screen;
                if(overlay.WindowPicked)mode=Mode.Window;
                if(mode==Mode.Color)
                {
                    if(chosen is Rectangle point) overlay.Samples.Add(snap.GetPixel(point.X,point.Y).ToArgb());
                    if(overlay.Samples.Count>0)
                    {
                        PresentOther(Shelf.AddColors(overlay.Samples),L.T("已取色"),new Rectangle(F.Cursor.Position,new D.Size(1,1)));
                        restore=false;
                    }
                    return;
                }
                if (chosen == null) return;
                var r = chosen.Value; target = r; target.Offset(bounds.Location);selection=target;
                if (mode is not (Mode.Gif or Mode.Scroll))
                {
                    using var image = overlay.MarkedResult ?? overlay.Extract(r);
                    if(mode==Mode.Region)
                    {
                        lastRegion=target;lastDesktop=bounds;
                        if(overlay.PinRequested)
                        {
                            new PinWindow(Images.Source(image),!trial).Show();
                            return;
                        }
                    }
                    if (mode == Mode.Ocr)
                    {
                        string text=await Images.ReadText(image);
                        if(string.IsNullOrWhiteSpace(text))
                            Push(new(Kind.Text,L.T("找不到文字"),L.T("請放大範圍後再試"),target,(L.T("重新框選"),()=>Run(Mode.Ocr)),Warning:true,History:false));
                        else { PresentOther(Shelf.AddText(text,image),L.T("已辨識文字"),target);restore=false; }
                        return;
                    }
                    if (overlay.OpenEditor || (mode is Mode.Region or Mode.Mark && p.For(mode).Review && overlay.PendingMarks.Length > 0))
                    {
                        if(overlay.DirectEdit)
                        {
                            restore=false;
                            var direct=new Editor(new Bitmap(image),p,location:target,store:store,unretained:true);
                            direct.Closed+=(_,_)=>{if(wasVisible && !Shelf.IsVisible && (!Shelf.Exiting || trial))Shelf.Reveal();};
                            direct.ShowForInput();return;
                        }
                        using var clean = overlay.Extract(r);
                        var editor = PrepareReview(clean,mode,source,target,overlay.PendingMarks);
                        editor.Closed += (_, _) => { if (wasVisible && !Shelf.IsVisible && (!Shelf.Exiting || trial)) Shelf.Reveal(); };
                        restore = false; editor.Show(); return;
                    }
                    restore = false; Output(image, mode, source, captured:target); return;
                }
            }
            if(!gif) await Task.Delay(120);
            if(!reuse) DesktopFlush();
            if (mode == Mode.Scroll)
            {
                using var stitched = await Stitcher.Run(target);
                if (stitched != null) { restore = false; Output(stitched, mode, source,captured:target); }
            }
            else
            {
                var opt=p.Recording with {Last=target};
                if(precise && new RecordingSetup(opt,()=>{},true).ShowDialog()!=true) return;
                if(precise) p.Recording=opt with {Last=p.Recording.Last};
                var state=recording=new RecordingState{WantCover=p.ResultDisplay==0 && !p.PrivateTips};
                var path=await Recorder.Run(p,mode,target,source,state,precise,GrabFrame);
                if(path==null && state.Recovery is {} copy)OfferRecovery(copy,source,state.Points.ToArray());
                if(path!=null)
                {
                    p.Recording.Last=target;
                    try { store.Write(p); } catch(Exception e) { Warn(L.T("GIF 已存檔，無法記住範圍。")+e.Message); }
                    restore=false;
                    PresentOther(Shelf.AddGif(path,state.Points.Count>0?state.Points.ToArray():null),
                        state.Limited?L.T("容量已滿，已存 GIF"):L.T("已儲存 GIF"),target,state.Limited,state);
                }
            }
        }
        catch (Exception ex)
        {
            restore=wasVisible;
            Push(new(Kind.Photo,L.T("擷取未完成"),ex.Message,selection,(L.T("重新擷取"),()=>Run(repeat?Mode.RepeatGif:precise?Mode.PreciseGif:mode)),
                (L.T("設定"),OpenSettings),Warning:true,History:false));
        }
        finally
        {
            preparingRegion=false;pendingScreen=null;regionOverlay=null;
            PinWindow.RestorePins(hidden);recording=null;busy=false;wasOpen=false;
            if(restore && (!Shelf.Exiting || trial))Shelf.Reveal();
            shelf?.EndCapture();
            if(restore && undoGif==null)TipWindow?.Resume();
            else if(TipWindow is {IsVisible:false})TipWindow.Dismiss();
            if(openHome && !disposed && (!Shelf.Exiting || trial)) Shelf.OpenFromTip();
        }
    }
    static void DesktopFlush() { Desktop.DwmFlush(); }
    internal Editor PrepareReview(Bitmap image, Mode mode, string source, Rectangle? area = null, EditorDocument.Mark[]? marks = null)
    {
        var flow = p.For(mode) with { };
        bool hasOutput = flow.Copy || flow.Save || flow.Remember;
        // A retry of the same image must not add a second history item or export.
        Bitmap? last = null;
        var delivered = new HashSet<string>();
        bool Confirm(Bitmap edited)
        {
            if (!ReferenceEquals(last,edited)) { delivered.Clear(); last = edited; }
            return Output(edited,mode,source,true,flow,delivered,area);
        }
        var editor = new Editor(new Bitmap(image), p, hasOutput ? Confirm : null,
            area, store, unretained:true, marks: marks, reviewOnly:flow.Review);
        if (flow.StartMask) editor.Select(Tool.Mask);
        return editor;
    }
    internal bool Output(Bitmap image, Mode mode, string source, bool edited = false, Flow? requested = null, HashSet<string>? delivered = null, Rectangle? captured=null,string? priorHistory=null)
    {
        var flow = requested ?? p.For(mode);
        if (!edited && flow.Review)
        {
            bool reopen=wasOpen;
            var editor = PrepareReview(image,mode,source,captured);
            editor.Closed += (_,_) => { if ((flow.Reveal || reopen) && !Shelf.IsVisible && (!Shelf.Exiting || trial)) Shelf.Reveal(); };
            editor.Show();
            return false;
        }
        var ok = new List<string>();
        var errors = new List<string>();
        bool wroteOutput = false;
        void Perform(string name, Action action)
        {
            if (delivered?.Contains(name) == true) { ok.Add(name); return; }
            try { action(); wroteOutput = true; ok.Add(name); delivered?.Add(name); }
            catch (Exception ex) { errors.Add(L.T(name) + L.T("失敗，") + ex.Message); }
        }
        if (flow.Copy) Perform("複製", () => Desktop.Copy(image));
        string? historyPath = priorHistory,outputPath=null;
        bool addedToHistory = delivered?.Contains("保留") == true;
        if (flow.Remember) Perform("保留", () => { historyPath = store.Add(image,p.MergeCopies); addedToHistory = true; });
        if (flow.Save)
        {
            string ext = p.Format.ToLowerInvariant();
            Perform("存檔", () => outputPath=Storage.Export(p, source, mode, ext, s => Storage.Encode(image, s, ext, p.Quality)));
        }
        bool success = ok.Count > 0 && errors.Count == 0;
        bool giveFeedback = success && wroteOutput;
        if (giveFeedback && flow.CaptureSound)
        {
            try { playShutter(); }
            catch (Exception ex) { Debug.WriteLine(L.T("快門音效無法播放，") + ex.Message); }
        }
        string message = $"{image.Width} × {image.Height} px" + (ok.Count > 0 ? "  ·  已" + string.Join("、", ok) : "");
        bool openEditor=!edited && (flow.Edit || ok.Count==0 || (flow.Copy && !ok.Contains("複製") && historyPath==null && outputPath==null));
        bool focus=flow.Display==2 && !openEditor && addedToHistory;
        bool show=wasOpen || shelf?.IsVisible==true || (flow.Reveal && addedToHistory && !openEditor && (!edited || success));
        if(show)
        {
            if(historyPath!=null && (focus || !Shelf.HoldView))Shelf.CacheCapture(historyPath,image);
            bool changed=addedToHistory?Shelf.Present(message,outputPath,true,focus):false;
            if(!addedToHistory)Shelf.Reveal();
            if(changed)Shelf.Avoid(captured);
            if(focus && changed)Shelf.FocusAfterCapture(true,giveFeedback && flow.ShakeOnFocus);
        }
        else if(addedToHistory)shelf?.DeferRefresh(message,outputPath);
        if(!openEditor && (!edited || success) && (!success || flow.Display==0 || (flow.Reveal && !addedToHistory)) && (wroteOutput || !success))
        {
            try {PhotoTip(image,captured,flow,source,mode,historyPath,outputPath,ok,!success);}
            catch(Exception ex){ Debug.WriteLine(ex);Notice(success?Outcome(ok.Contains("複製"),addedToHistory,ok.Contains("存檔")):L.T("部分輸出未完成"),!success); }
        }
        else if(!success)Warn(p.PrivateTips?L.T("部分輸出未完成"):string.Join(Environment.NewLine,errors));
        if (openEditor) new Editor(new Bitmap(image), p, store: store, unretained: ok.Count == 0,
            copyFailed: flow.Copy && !ok.Contains("複製")){VersionSource=historyPath}.Show();
        return success;
    }
    public void Dispose()
    {
        updateTimer?.Stop();disposed=true;
        ClearTip();undoGif?.Close(); saveTimer.Stop(); store.Recognized=null;
        try { if(!trial)printScreen.Shutdown(); }
        catch (Exception ex) { UI.Error(L.T("Print Screen 尚未完全還原，請重新啟動 PixelGrab 並開啟 Print Screen 設定。") + ex.Message); }
        finally { keys.Dispose(); tray.Visible = false; tray.ContextMenuStrip?.Dispose(); tray.Dispose(); }
        store.Write(p);
    }
}
