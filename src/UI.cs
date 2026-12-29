using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Interop;
using System.Diagnostics;
using System.Windows.Input;
using Microsoft.Win32;

namespace PixelGrab;

internal static partial class UI
{
    public const string Accent = "Accent", Muted = "Muted", Ink = "Ink";
    public static Brush Brush(string hex) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
    static bool initialized;
    public static void Init()
    {
        if (initialized) return;
        L.Captions();
        Paint(Application.Current.Resources, Skin);
        Application.Current.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/PixelGrab;component/Theme.xaml", UriKind.Relative) });
        initialized = true;
    }
    // Only called after an explicit action. Passive notifications never activate a window.
    internal static void OpenForInput(Window window,UIElement target)
    {
        if(window.WindowState==WindowState.Minimized)window.WindowState=WindowState.Normal;
        FocusManager.SetFocusedElement(window,target);
        if(!window.IsVisible)
        {
            window.ShowActivated=false;
            window.Show();
        }
        var handle=new WindowInteropHelper(window).Handle;
        if(Desktop.GetForegroundWindow()!=handle)Desktop.SetForegroundWindow(handle);
        if(!window.IsActive)window.Activate();
        void FocusTarget()
        {
            if(window.IsActive && target.IsVisible && Window.GetWindow(target)==window && !target.IsKeyboardFocused)
                Keyboard.Focus(target);
        }
        FocusTarget();
        window.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input,new Action(FocusTarget));
    }
    public static void Surface(Window w, string title, double width, double height)
    {
        Init();
        StyleWindow(w);
        w.Title = title; w.Width = width; w.Height = height;
        w.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        w.SourceInitialized += (_, _) => Desktop.SetWindowDisplayAffinity(new WindowInteropHelper(w).Handle, 0x11);
    }
    public static TextBlock Text(string s, double size = 13, string tone = Ink, bool bold = false)
    {
        var label = new TextBlock
        {
            Text = s, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap
        };
        label.SetResourceReference(TextBlock.ForegroundProperty, tone);
        return label;
    }
    public static TextBlock Text(string s, double size, Brush brush, bool bold = false)
    {
        var label = Text(s, size, Ink, bold);
        label.Foreground = brush;
        return label;
    }
    public static Button Btn(string text, Action action, bool primary = false, string? tip = null)
    {
        var b = new Button { Content = text, ToolTip = tip };
        if (primary) SetPrimary(b, true);
        b.Click += (_, _) => { try { action(); } catch (Exception ex) { Error(ex.Message); } };
        return b;
    }
    public static void SetPrimary(Button button, bool on)
    {
        button.SetResourceReference(Control.BackgroundProperty, on ? "Primary" : "Face");
        button.SetResourceReference(Control.ForegroundProperty, on ? "OnPrimary" : Ink);
    }
    public static Button Symbol(string glyph, string tip, Action action)
    {
        var b = Btn(glyph, action, false, tip);
        b.FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        b.FontSize = 15; b.Padding = new Thickness(7, 4, 7, 4); b.Background = Brushes.Transparent; b.BorderBrush = Brushes.Transparent;
        System.Windows.Automation.AutomationProperties.SetName(b, tip);
        return b;
    }
    public static void Dock(DockPanel host, UIElement child, Dock side)
    {
        DockPanel.SetDock(child, side); host.Children.Add(child);
    }
    public static void ShowFile(string path) => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    internal static string LocalPath(string path)
    {
        if(!Compat.FullPath(path) || path.StartsWith(@"\\.\") || path.StartsWith(@"\\?\"))
            throw new IOException(L.T("請選擇完整的資料夾或檔案路徑。"));
        return Path.GetFullPath(path);
    }
    internal static void OpenFolder(string path)
    {
        string folder=LocalPath(path);
        if(File.Exists(folder)) throw new IOException(L.T("這是檔案，請選擇資料夾。"));
        Directory.CreateDirectory(folder);
        ShowFile(folder);
    }
    internal static ProcessStartInfo FileAction(string path,bool locate)
    {
        var file=LocalPath(path);
        if(!File.Exists(file)) throw new IOException(L.T("找不到檔案，可能已移動或移除。"));
        if(locate)
            return new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),
                "/select,\""+file+"\"") { UseShellExecute=false };
        if(Path.GetExtension(file).ToLowerInvariant() is not (".png" or ".jpg" or ".jpeg" or ".bmp" or ".gif" or ".txt"))
            throw new IOException(L.T("此格式請使用「開啟檔案位置」查看。"));
        return new ProcessStartInfo(file) { UseShellExecute=true,Verb="open" };
    }
    internal static void OpenResult(string path) => Process.Start(FileAction(path,false))?.Dispose();
    internal static void OpenLocation(string path) => Process.Start(FileAction(path,true))?.Dispose();
    internal static void OpenLink(TextBlock status,string path)
    {
        var message=status.Text;
        var link=new Hyperlink(new Run(L.T("開啟"))) { ToolTip=path+L.T("\n右鍵開啟檔案位置"),FontWeight=FontWeights.SemiBold };
        link.SetResourceReference(Hyperlink.ForegroundProperty,Accent);
        link.Click+=(_,_)=>{try{OpenResult(path);}catch(Exception ex){Error(ex.Message);}};
        link.PreviewMouseRightButtonUp+=(_,e)=>{
            e.Handled=true;
            try{OpenLocation(path);}catch(Exception ex){Error(ex.Message);}
        };
        status.Inlines.Clear();
        status.Inlines.Add(link);
        status.Inlines.Add(new Run("   "+message));
    }
    public static string? Save(D.Bitmap bitmap, Preferences p)
    {
        var dialog = new SaveFileDialog
        {
            Filter = L.T("PNG 圖片|*.png|JPEG 圖片|*.jpg|BMP 圖片|*.bmp"),
            FilterIndex = p.Format == "JPG" ? 2 : p.Format == "BMP" ? 3 : 1,
            FileName = Storage.Name(p, "PixelGrab", Mode.Mark, DateTime.Now, 1),
            OverwritePrompt = true
        };
        if (Directory.Exists(p.Folder)) dialog.InitialDirectory = p.Folder;
        if (dialog.ShowDialog() != true) return null;
        using var ms = new MemoryStream(); Storage.Encode(bitmap, ms, Path.GetExtension(dialog.FileName).TrimStart('.'), p.Quality);
        File.WriteAllBytes(dialog.FileName, ms.ToArray());
        return dialog.FileName;
    }
    public static async Task Ocr(D.Bitmap image)
    {
        string text = await Images.ReadText(image);
        if (string.IsNullOrWhiteSpace(text)) { Error(L.T("沒有辨識到文字，請擴大範圍或檢查語言套件。")); return; }
        Clipboard.SetText(text);
        OcrResult(text).Show();
    }
    internal static Window OcrResult(string text)
    {
        var w = new Window(); Surface(w, L.T("PixelGrab    /    文字辨識"), 530, 360);
        w.MinWidth = 320; w.MinHeight = 230;
        var dock = new DockPanel { Margin = new Thickness(16) };
        var value = new TextBox
        {
            Text = text, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalContentAlignment = VerticalAlignment.Top,
            FontSize = 15, Padding = new Thickness(12), VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        var copy = Btn(L.T("複製文字"), () => Clipboard.SetText(value.Text), true);
        copy.HorizontalAlignment = HorizontalAlignment.Right;
        Dock(dock, Text(L.T("已複製辨識結果"), 15, Accent, true).Space(0, 0, 0, 12), System.Windows.Controls.Dock.Top);
        Dock(dock, copy.Space(0, 12, 0, 0), System.Windows.Controls.Dock.Bottom);
        dock.Children.Add(value); w.Content = dock; return w;
    }
    public static T Space<T>(this T c, double left, double top, double right, double bottom) where T : FrameworkElement
    { c.Margin = new Thickness(left, top, right, bottom); return c; }
}

internal sealed partial class Shelf : Window
{
    readonly Storage store;
    readonly System.Windows.Threading.DispatcherTimer expire = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly Action appearance;
    readonly Action? help, hint;
    readonly Func<bool>? needsHelp;
    bool trial;
    internal void TrialLabel()
    {
        trial=true;
        prefs.TipsSeen=3;
        RefreshList(L.T("測試模式 · 按 × 結束，測試輸出將清除"));
    }
    void HideToTray()
    {
        if(trial){Close();return;}
        Hide();
        if (prefs.TrayHintSeen || hint == null) return;
        prefs.TrayHintSeen = true; persist(prefs); hint();
    }
    (string path, byte[] png)? removed;
    ShelfPanel Panel => (ShelfPanel)Content;
    internal Button? Latest => (Content as ShelfPanel)?.Latest;
    string? pendingNote,pendingFile;
    readonly Dictionary<(string Path, int Width), System.Windows.Media.Imaging.BitmapSource> thumbs = [];
    readonly Action<Mode> capture;
    readonly Action settings;
    readonly Action<Preferences> persist;
    Preferences prefs;
    public bool Exiting;
    public Shelf(Storage store, Preferences prefs, Action<Mode> capture, Action settings, Action<Preferences> persist, Action? appearance = null, bool deferHistory = false, Action? help = null, Action? hint = null, Func<bool>? needsHelp=null)
    {
        library=new Library(store);
        AllowDrop=true;
        Drop+=(_,e)=>
        {
            if(e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length>0 && e.OriginalSource is not TextBox)
                try { ImportMedia(files[0]); } catch(Exception ex) { UI.Error(ex.Message); }
        };
        this.help = help; this.hint = hint; this.needsHelp=needsHelp;
        this.store = store; this.prefs = prefs; this.capture = capture; this.settings = settings; this.persist = persist;
        this.appearance = appearance ?? settings;
        store.VersionAdded += OnVersionAdded;
        UI.Surface(this, "PixelGrab", prefs.Width, prefs.Height); MinHeight = prefs.Compact ? 215 : 298; MinWidth = 340;
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.CanResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        System.Windows.Shell.WindowChrome.SetWindowChrome(this, new System.Windows.Shell.WindowChrome
        {
            CaptionHeight = 0,
            ResizeBorderThickness = new Thickness(5),
            GlassFrameThickness = new Thickness(0),
            CornerRadius = new CornerRadius(10)
        });
        ShowActivated = false; ShowInTaskbar = false;
        Deactivated += (_, _) => StopShake();
        IsVisibleChanged += (_, _) => { if (!IsVisible) StopShake(); };
        expire.Tick += (_, _) => { if(Environment.TickCount-removedAt>=12000) Forget();else Countdown(); };
        PreviewKeyUp+=(_,e)=>{if(e.Key==Key.Space) CloseZoom();};
        Deactivated+=(_,_)=>CloseZoom();
        IsVisibleChanged+=(_,_)=>{if(!IsVisible){CloseZoom();RestoreLocation();}};
        Closed += (_, _) => { (Content as ShelfPanel)?.ReleasePreview(); store.VersionAdded -= OnVersionAdded; expire.Stop(); removedItem=null; removed = null; };
        SourceInitialized += (_, _) => Place();
        Closing += (_, e) => { if (!Exiting) { e.Cancel = true; HideToTray(); } };
        PreviewKeyDown += (_,e) =>
        {
            if(e.Key==Key.Escape && Content is ShelfPanel active && active.CancelExtra()){e.Handled=true;return;}
            if(e.Key==Key.Escape && Content is ShelfPanel {PreviewingText:true} preview)
            {preview.HideTextPreview();e.Handled=true;return;}
            if(Content is ShelfPanel {Reading:true} reader)
            {
                if(e.Key==Key.Escape){reader.ExitText();e.Handled=true;}
                return;
            }
            if (e.OriginalSource is TextBox or ComboBox or System.Windows.Controls.Primitives.RangeBase || Content==null) return;
            try { if(HandleShelfKey(e.Key,Keyboard.Modifiers,e.IsRepeat)){e.Handled=true;return;} }
            catch(Exception ex){Panel.SetNote(ex.Message);e.Handled=true;return;}
            if(e.Key==Key.Escape && unseen>0){ShowRecent();e.Handled=true;return;}
            if (e.Key == Key.Escape && Content is ShelfPanel panel && panel.Latest != null)
            { panel.SelectPhoto(0); e.Handled = true; }
        };
        LocationChanged += (_, _) => Track(); SizeChanged += (_, _) => Track();
        Apply(prefs, deferHistory);
    }
    void Place()
    {
        var work = F.Screen.FromPoint(F.Cursor.Position).WorkingArea;
        int x = prefs.X ?? (work.Right - (int)Width - 32), y = prefs.Y ?? (work.Bottom - (int)Height - 32);
        var area = F.Screen.FromPoint(new D.Point(x, y)).WorkingArea;
        var h = new WindowInteropHelper(this).Handle;
        Desktop.GetWindowRect(h, out var r);
        x = Compat.Clamp(x, area.X, Math.Max(area.X, area.Right - r.Bounds.Width));
        y = Compat.Clamp(y, area.Y, Math.Max(area.Y, area.Bottom - r.Bounds.Height));
        Desktop.SetWindowPos(h, IntPtr.Zero, x, y, 0, 0, 0x15);
    }
    void Track()
    {
        if (temporary || !IsLoaded || !IsVisible || WindowState != WindowState.Normal) return;
        if (Desktop.GetWindowRect(new WindowInteropHelper(this).Handle, out var r))
        {
            prefs.X = r.Left; prefs.Y = r.Top; prefs.Width = ActualWidth; prefs.Height = ActualHeight;
            persist(prefs);
        }
    }
    void OnVersionAdded() => DeferRefresh(L.T("已保留編輯版本"));
    public void Apply(Preferences p, bool deferHistory = false)
    {
        UI.ApplyPalette(p.PixelColor);
        bool syncOcr = prefs.SaveOcr != p.SaveOcr;
        prefs = p; Opacity = p.Opacity / 100.0; Topmost = p.Topmost;
        if (deferHistory) { pendingNote = L.T("等待擷取"); return; }
        if(syncOcr) library.Save(prefs.SaveOcr);
        RefreshList(Content == null ? L.T("等待擷取") : L.T("設定已更新"));
    }
    public void Reveal()
    {
        if (pendingNote != null) RefreshList(pendingNote,pendingFile);
        if (!IsVisible) Show();
        var h = new WindowInteropHelper(this).Handle;
        if (WindowState == WindowState.Minimized) Desktop.ShowWindow(h, 4);
        Desktop.SetWindowPos(h, Topmost ? new IntPtr(-1) : IntPtr.Zero, 0, 0, 0, 0, 0x53);
    }
    public void FocusAfterCapture(bool addedToHistory, bool shake)
    {
        // Only activate after a completed capture. Passive reveals always keep ShowActivated off.
        var view = Panel;
        var latest = addedToHistory ? Latest : null;
        if (!IsActive) Activate();
        if (IsActive)
        {
            if (latest != null) latest.Focus();
            else Focus();
        }
        // The gallery can finish loading after activation. Ignore stale or denied focus requests.
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() =>
        {
            if (!IsActive || !IsVisible || Content != view ||
                Desktop.GetForegroundWindow() != new WindowInteropHelper(this).Handle) return;
            if (latest is { IsVisible: true, IsKeyboardFocused: false }) latest.Focus();
            if (!shake || !SystemParameters.ClientAreaAnimation) return;
            // Animate the frame inside the window so Track() never saves a temporary position.
            var offset = new TranslateTransform();
            view.RenderTransform = offset;
            offset.BeginAnimation(TranslateTransform.XProperty, CaptureShake());
        }));
    }
    internal static DoubleAnimationUsingKeyFrames CaptureShake()
    {
        var animation = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
        foreach (var (ms, x) in new[] { (0, 0), (30, 4), (76, -3), (119, 2), (165, 0) })
            animation.KeyFrames.Add(new LinearDoubleKeyFrame(x, TimeSpan.FromMilliseconds(ms)));
        return animation;
    }
    void StopShake()
    {
        if (Content is ShelfPanel { RenderTransform: TranslateTransform offset })
            offset.BeginAnimation(TranslateTransform.XProperty, null);
    }
    void ShowModes() => ModeMenu().IsOpen=true;
    internal ContextMenu ModeMenu()
    {
        var menu=new ContextMenu();
        MenuItem Entry(Mode mode,string? name=null)
        {
            var item=new MenuItem {Header=name??Preferences.Label(mode),InputGestureText=prefs.Keys.GetValueOrDefault(mode,""),Tag=mode};
            item.Click+=(_,_)=>capture(mode);
            return item;
        }
        menu.Items.Add(Entry(Mode.Window));
        menu.Items.Add(Entry(Mode.Screen,L.T("全螢幕截圖")));
        menu.Items.Add(Entry(Mode.Scroll,L.T("長截圖")));
        menu.Items.Add(Entry(Mode.Gif));
        menu.Items.Add(Entry(Mode.Ocr));
        menu.Items.Add(Entry(Mode.Color));
        menu.Items.Add(new Separator());
        var extra=new MenuItem {Header=L.T("進階工具")};
        extra.SetResourceReference(Control.TemplateProperty,"ToolSubmenu");
        foreach(var m in new[]{Mode.All,Mode.Free,Mode.Mark}) extra.Items.Add(Entry(m));
        extra.Items.Add(new Separator());
        extra.Items.Add(Entry(Mode.RepeatGif));
        extra.Items.Add(Entry(Mode.PreciseGif));
        var open=new MenuItem { Header=L.T("開啟 GIF 剪輯…") };
        open.Click+=(_,_)=>{ try {PickGif();} catch(Exception e){UI.Error(e.Message);} };
        extra.Items.Add(open);
        menu.Items.Add(extra);
        if(help!=null && needsHelp?.Invoke()==true)
        {
            var item=new MenuItem { Header=L.T("截圖鍵沒反應？") };
            item.Click+=(_,_)=>help();
            menu.Items.Add(item);
        }
        return menu;
    }
    void Forget()
    {
        expire.Stop(); removedItem=null; removed = null; (Content as ShelfPanel)?.HideUndo();
    }
    internal void Remove(string path)
    {
        if (!store.History().Contains(path)) return;
        byte[] png = File.ReadAllBytes(path);
        File.Delete(path);
        Forget(); removed = (path, png);
        StartUndo();
        RefreshList(L.T("已移除一張"));
    }
    internal void Restore()
    {
        if(removedItem is {} item)
        {
            if(!library.Reinsert(item,prefs.SaveOcr)){Panel.SetNote(L.T("此分類已滿，無法復原"));return;}
            Forget();RefreshList(L.T("已復原"));return;
        }
        if (removed is not { } entry) return;
        if (store.History().Length >= 10)
        {
            Panel.SetNote(L.T("歷史已滿，可另存圖片"));
            using var stream = new MemoryStream(entry.png); using var bitmap = new D.Bitmap(stream);
            if (UI.Save(bitmap, prefs) is string output) { Forget(); Panel.SetNote(L.T("已另存圖片"),output); }
            return;
        }
        using (var file = File.Open(entry.path, FileMode.CreateNew, FileAccess.Write)) file.Write(entry.png, 0, entry.png.Length);
        Forget(); RefreshList(L.T("已復原"));
    }
    void CopyFile(string path)
    {
        using var bmp = Storage.Open(path); Desktop.Copy(bmp); Panel.SetNote(L.T("已複製圖片"));
    }
    void SaveFile(string path)
    {
        using var bmp = Storage.Open(path); if (UI.Save(bmp, prefs) is string output) Panel.SetNote(L.T("已另存圖片"),output);
    }
    void PinPhoto(string path)
    {
        if(PinWindow.ContainsFile(path))return;
        new PinWindow(path,!trial).Show();
        Panel.SetNote(L.T("已釘在桌面 · 右鍵調整"));
    }
    void EditFile(string path) => new Editor(Storage.Open(path), prefs, store: store){VersionSource=path}.Show();
    internal void CacheCapture(string path, D.Bitmap snapshot)
    {
        // Build both previews before the caller disposes the full-size capture.
        // Neither the full bitmap nor a stream to its file is kept alive.
        try
        {
            D.Size Fit(int width, int height, int maxWidth)
            {
                double factor = Math.Min(1, Math.Min((double)maxWidth / width, 480.0 / height));
                return new D.Size(Math.Max(1,(int)(width*factor)),Math.Max(1,(int)(height*factor)));
            }
            using var preview = new D.Bitmap(snapshot, Fit(snapshot.Width,snapshot.Height,prefs.Compact ? 300 : 740));
            var pixels = Images.Source(preview);
            if (!prefs.Compact) thumbs[(path,740)] = pixels;
            if (preview.Width <= 300) thumbs[(path,300)] = pixels;
            else
            {
                using var tile = new D.Bitmap(preview, Fit(preview.Width,preview.Height,300));
                thumbs[(path,300)] = Images.Source(tile);
            }
        }
        catch (Exception ex) when (ex is ArgumentException or System.Runtime.InteropServices.ExternalException)
        {
            Debug.WriteLine(ex.Message); // Fall back to the PNG when setting up the gallery.
        }
    }
    void ConfigureThumbnail(Button b, string path, bool large)
    {
        b.ToolTip = File.GetLastWriteTime(path).ToString("MM/dd HH:mm:ss") + L.T("  ·  單擊選取，雙擊編輯，拖出傳送檔案，右鍵更多");
        try
        {
            int width = large ? 740 : 300;
            if (large)
                foreach (var key in thumbs.Keys.Where(k => k.Width == 740 && k.Path != path).ToArray()) thumbs.Remove(key);
            if (!thumbs.TryGetValue((path,width), out var thumb))
                thumbs[(path,width)] = thumb = Storage.Thumb(path, width);
            b.Content = new Image { Source = thumb, Stretch = large ? Stretch.Uniform : Stretch.UniformToFill, ClipToBounds = true };
        }
        catch { b.Content = L.T("無法讀取"); }
        var menu = new ContextMenu();
        void Row(string title, Action action)
        {
            var item = new MenuItem { Header = title };
            item.Click += (_, _) => { try { action(); } catch (Exception ex) { UI.Error(ex.Message); } }; menu.Items.Add(item);
        }
        Row(L.T("複製圖片"), () => CopyFile(path)); Row(L.T("另存新檔"), () => SaveFile(path));
        Row(L.T("釘在桌面"),()=>PinPhoto(path));
        var pinCommand=(MenuItem)menu.Items[menu.Items.Count-1];
        menu.Opened+=(_,_)=>pinCommand.Visibility=PinWindow.ContainsFile(path)?Visibility.Collapsed:Visibility.Visible;
        if(filter!=Kind.Stars) Row(L.T("從歷史移除"), () => Remove(path));
        b.ContextMenu = menu;
        if(large)b.ToolTip=L.T("拖曳框選局部 · 雙擊編輯 · Ctrl＋拖曳分享");
        else b.ToolTip+=L.T(" · Ctrl＋點擊多選");
        WireDrag(b,path,requireCtrl:large);
    }
    internal static void WireDrag(Button b,string path,Action<bool>? dragging=null,bool requireCtrl=false)
    {
        Point? origin = null;
        b.PreviewMouseLeftButtonDown += (_, e) => origin = !requireCtrl || Keyboard.Modifiers==ModifierKeys.Control ? e.GetPosition(b) : null;
        b.PreviewMouseLeftButtonUp += (_, _) => origin = null;
        b.PreviewMouseMove += (_, e) =>
        {
            if (origin is not Point start || e.LeftButton != MouseButtonState.Pressed || !b.IsMouseCaptured) return;
            var delta = e.GetPosition(b) - start;
            if (Math.Abs(delta.X) < Math.Max(7, SystemParameters.MinimumHorizontalDragDistance) &&
                Math.Abs(delta.Y) < Math.Max(7, SystemParameters.MinimumVerticalDragDistance)) return;
            origin = null; b.ReleaseMouseCapture();
            if (!File.Exists(path)) return;
            var data = new DataObject(); data.SetFileDropList(new System.Collections.Specialized.StringCollection { path });
            var brush=(b.Content as Border)?.Background as ImageBrush;
            var ghost=new System.Windows.Controls.Primitives.Popup {AllowsTransparency=true,IsHitTestVisible=false,
                Placement=System.Windows.Controls.Primitives.PlacementMode.AbsolutePoint,
                Child=new Border{BorderBrush=UI.Skin.Line,BorderThickness=new Thickness(2),Background=UI.Skin.Paper,
                    Opacity=.76,Child=new Image{Width=88,Height=58,Source=brush?.ImageSource}}};
            void TrackDrag(object sender,GiveFeedbackEventArgs e)
            {
                var cursor=F.Cursor.Position;
                var dpi=VisualTreeHelper.GetDpi(b);
                ghost.HorizontalOffset=cursor.X/dpi.DpiScaleX+16;ghost.VerticalOffset=cursor.Y/dpi.DpiScaleY+16;
                ghost.IsOpen=true;
            }
            if(brush!=null && SystemParameters.ClientAreaAnimation)b.GiveFeedback+=TrackDrag;
            dragging?.Invoke(true);
            try{DragDrop.DoDragDrop(b,data,DragDropEffects.Copy);}
            finally{b.GiveFeedback-=TrackDrag;ghost.IsOpen=false;dragging?.Invoke(false);}
        };
    }
    internal void DeferRefresh(string note,string? file=null)
    {
        if (IsVisible) RefreshList(note,file);
        else { pendingNote = note; pendingFile=file; (Content as ShelfPanel)?.ReleasePreview(); Content = null; thumbs.Clear(); }
    }
    public void RefreshList(string note,string? output=null,Entry[]? entries=null)
    {
        if(note.Contains(" px") || note.Contains(L.T("已保留編輯版本"))) { filter=Kind.All; page=0; }
        var all=entries??library.List(filter);
        page=Compat.Clamp(page,0,Math.Max(0,(all.Length-1)/10));
        var files=all.Skip(page*10).Take(10).ToArray();
        CloseZoom(); current=files;unseen=0;
        var photos=files.Where(x=>x.Kind==Kind.Photo).Select(x=>x.Value).ToArray();
        pendingNote = pendingFile = null;
        foreach (var key in thumbs.Keys.ToArray())
            if (!photos.Contains(key.Path) || (key.Width == 740 && (prefs.Compact || key.Path != files[0].Value))) thumbs.Remove(key);
        void Run(ShelfCommand action, int index)
        {
            if (action is ShelfCommand.Edit or ShelfCommand.Save or ShelfCommand.Copy) Panel.EndPeek();
            switch (action)
            {
                case ShelfCommand.Appearance: appearance(); break;
                case ShelfCommand.Capture: capture(Mode.Region); break;
                case ShelfCommand.Settings: settings(); break;
                case ShelfCommand.Modes: ShowModes(); break;
                case ShelfCommand.Hide: HideToTray(); break;
                case ShelfCommand.Layout:
                    int prior = Panel.Selected;
                    if (prefs.Compact) prefs.CompactHeight = Height; else prefs.PreviewHeight = Height;
                    prefs.Compact = !prefs.Compact;
                    MinHeight = prefs.Compact ? 215 : 298;
                    Height = Compat.Clamp(prefs.Compact ? prefs.CompactHeight : prefs.PreviewHeight, MinHeight, 1400);
                    prefs.Height = Height;
                    persist(prefs); RefreshList(L.T("已切換檢視"));
                    if (prior > 0) Panel.SelectPhoto(prior);
                    if (IsLoaded) Dispatcher.BeginInvoke(new Action(Place));
                    break;
                case ShelfCommand.Undo: Restore(); break;
                case ShelfCommand.Part: Part(files[index].Value,Panel.PartArea);break;
                case ShelfCommand.Vertical: case ShelfCommand.Horizontal: case ShelfCommand.Batch: case ShelfCommand.Compare:
                    Multi(action,Panel.Picks.Select(i=>files[i].Value).ToArray());break;
                case ShelfCommand.Pin: PinPhoto(files[index].Value);break;
                case ShelfCommand.Edit: EditEntry(files[index]); break;
                case ShelfCommand.Copy: TryCopy(files[index],index); break;
                case ShelfCommand.Save: SaveEntry(files[index]); break;
                case ShelfCommand.Filter: Filters(all.Length); break;
            }
        }
        var panel = new ShelfPanel(prefs, files.Length, note, removed != null || removedItem!=null,
            (button, index, large) => ConfigureEntry(button, files[index], large), Run, files,filter,page,all.Length);
        if(output!=null) panel.SetNote(note,output);
        if(trial)
        {
            panel.Header.Children.OfType<TextBlock>().First().Text=L.T("測試模式");
            var close=panel.Header.Children.OfType<Button>().Skip(1).First();
            close.Content="×";close.FontFamily=FontFamily;close.ToolTip=L.T("結束測試並清除測試資料");
        }
        panel.Header.MouseLeftButtonDown += (_, e) =>
        {
            if (!e.Handled && e.ButtonState == MouseButtonState.Pressed) {temporary=false;DragMove();Track();}
        };
        (Content as ShelfPanel)?.ReleasePreview();
        Background = panel.Skin.Paper;
        Content = panel;
        Countdown();
    }
}
