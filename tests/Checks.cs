using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Linq;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Threading.Tasks;
using PixelGrab;
using W = System.Windows;
using Controls = System.Windows.Controls;

internal static partial class Checks
{
    static int assertions;
    [DllImport("user32")] static extern nint SendMessage(nint h, int message, nint w, nint l);
    [DllImport("user32")] static extern void keybd_event(byte key, byte scan, uint flags, nuint extra);
    // A background test with only SendMessage has not received the user's input.
    // Exercise the foreground transition after a real WM_HOTKEY, using a test-only key.
    static void SimulateCaptureHotkey()
    {
        const byte f24 = 0x87;
        using var source = new W.Interop.HwndSource(new W.Interop.HwndSourceParameters("PixelGrab test")
            { ParentWindow = new IntPtr(-3), WindowStyle = 0 });
        var frame = new DispatcherFrame();
        bool received = false;
        source.AddHook((nint hwnd, int message, nint w, nint l, ref bool handled) =>
        {
            if (message == 0x312 && w == 9) { received = true; frame.Continue = false; handled = true; }
            return IntPtr.Zero;
        });
        if (!Desktop.RegisterHotKey(source.Handle, 9, 0x4000, f24))
            throw new InvalidOperationException("F24 is in use, cannot test foreground handoff");
        var timeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        timeout.Tick += (_, _) => frame.Continue = false;
        try
        {
            timeout.Start();
            keybd_event(f24, 0, 0, 0);
            keybd_event(f24, 0, 2, 0);
            Dispatcher.PushFrame(frame);
            Check(received, "test hotkey received by test window");
        }
        finally { timeout.Stop(); Desktop.UnregisterHotKey(source.Handle, 9); }
    }
    static void Drag(nint h, int x1, int y1, int x2, int y2)
    {
        SendMessage(h, 0x201, 1, (y1 << 16) | x1); SendMessage(h, 0x200, 1, (y2 << 16) | x2); SendMessage(h, 0x202, 0, (y2 << 16) | x2);
    }
    static void Check(bool ok, string description)
    {
        if (!ok) throw new Exception(description);
        Console.WriteLine("PASS " + description); assertions++;
    }
    [STAThread]
    static int Main(string[] args)
    {
        System.Threading.Thread.CurrentThread.CurrentUICulture = new System.Globalization.CultureInfo("zh-TW");
        if(args.Length==1 && args[0]=="--live-update")return LiveUpdate();
        if(args.Length==2 && args[0]=="--maintenance-child")return MaintenanceChild(args[1]);
        if (!args.Contains("--bench")) return RunTests(args);
        var app = new W.Application { ShutdownMode = W.ShutdownMode.OnExplicitShutdown };
        var root = Directory.CreateDirectory(Path.GetFullPath(Path.Combine("artifacts", Guid.NewGuid().ToString("N"))));
        Benchmark(root.FullName,args.Contains("--first"),args.Contains("--tips"));
        return 0;
    }

    static int RunTests(string[] args)
    {
        try
        {
            var app = new W.Application { ShutdownMode = W.ShutdownMode.OnExplicitShutdown };
            UI.Init();
            var workspace = args.SingleOrDefault(a => a.StartsWith("--workspace=", StringComparison.Ordinal));
            string root = Path.GetFullPath(Path.Combine(workspace?.Substring("--workspace=".Length) ?? "artifacts", Guid.NewGuid().ToString("N")));
            Directory.CreateDirectory(root);
            Console.WriteLine(root);
            if(args.Contains("--languages")) { CheckLanguages(root,true); return 0; }
            CheckUpdates(root);
            if(args.Contains("--media")) CheckLanguages(root,args.Contains("--ui"));
            if(args.Contains("--media") || args.Contains("--ui"))
                CheckLoginStartup(Directory.CreateDirectory(Path.Combine(root,"startup-tests")).FullName,args.Contains("--ui"));
            if (args.Contains("--print-input"))
            {
                CheckPrintInput(root, args.Contains("--register-print"));
                Console.WriteLine($"OK {assertions} input checks");
                return 0;
            }
            Task.Run(() => CheckPrintScreen(root)).GetAwaiter().GetResult();
            var store = new Storage(root);
            File.WriteAllText(Path.Combine(root, "settings.json"), """{"Actions":{"Region":{"Reveal":true,"Sound":false}}}""");
            var legacy = store.Read().For(Mode.Region);
            Check(!legacy.FocusAfterCapture && legacy.CaptureSound && legacy.ShakeOnFocus, "legacy settings retain passive capture and enable new feedback");
            File.WriteAllText(Path.Combine(root, "settings.json"), """{"Keys":{"Video":"Ctrl+Shift+M","Gif":"Ctrl+Shift+G"},"Actions":{"Region":{"FocusAfterCapture":true}},"Speaker":true}""");
            var updated = store.Read();
            Check(updated.Keys.Count == 2 && updated.Keys[Mode.RepeatGif]=="Ctrl+Alt+PrintScreen" && updated.Keys[Mode.Gif] == "Ctrl+Shift+G" && updated.For(Mode.Region).FocusAfterCapture &&
                !Preferences.Modes.Contains(Mode.Video), "legacy MP4 entry retired without losing GIF and capture preferences");
            Shutter.Load();
            var shakeFrames = Shelf.CaptureShake().KeyFrames.Cast<W.Media.Animation.DoubleKeyFrame>().ToArray();
            Check(shakeFrames.First().Value == 0 && shakeFrames.Last().Value == 0 && shakeFrames.Last().KeyTime.TimeSpan.TotalMilliseconds <= 200
                && shakeFrames.Any(k => k.Value > 0) && shakeFrames.Any(k => k.Value < 0) && shakeFrames.All(k => Math.Abs(k.Value) <= 4),
                "brief horizontal shake returns to origin");
            var p = new Preferences { Folder = Path.Combine(root, "output"), Organize = "依程式", X = -45, Y = 120 };
            p.For(Mode.Region).Save = true;
            p.For(Mode.Window).FocusAfterCapture = true;
            p.For(Mode.Window).CaptureSound = p.For(Mode.Window).ShakeOnFocus = false;
            store.Write(p);
            var loaded = store.Read();
            Check(loaded.For(Mode.Window).FocusAfterCapture && !loaded.For(Mode.Region).FocusAfterCapture, "capture focus persists independently per mode");
            Check(!loaded.For(Mode.Window).CaptureSound && !loaded.For(Mode.Window).ShakeOnFocus && loaded.For(Mode.Region).CaptureSound
                && loaded.For(Mode.Region).ShakeOnFocus, "mute and shake settings persist per mode");
            var quiet = loaded.For(Mode.Window).WithPreset(2);
            Check(quiet.PresetIndex() == 2 && !quiet.CaptureSound && !quiet.ShakeOnFocus, "feedback preferences survive changing presets without affecting preset identity");
            Check(loaded.X == -45 && loaded.For(Mode.Region).Save && !loaded.For(Mode.All).Save, "per-mode persistence, negative monitor origin");
            var now = new DateTime(2025, 12, 31, 23, 59, 11);
            Check(Storage.Name(p, "Chrome", Mode.Screen, now, 4) == "PixelGrab_20251231_235911_004", "name template");
            Check(Storage.Clean("..") == "PixelGrab" && Storage.Clean("CON") == "_CON" && Storage.Clean("a/b") == "a_b", "sanitization");
            Check(Bindings.Parse("Ctrl+Shift+A") == (6u, 65u), "hotkey parse");
            bool reserved = false;
            Check(Bindings.Parse("Alt+PrintScreen")== (1u,44u) && Bindings.Parse("Ctrl+Alt+PrintScreen")== (3u,44u),"modified Print Screen GIF commands");
            try { Bindings.Parse("PrintScreen"); } catch (ArgumentException) { reserved = true; }
            Check(reserved, "unmodified PrintScreen remains reserved");
            updated.Keys[Mode.Gif]=""; updated.Keys[Mode.RepeatGif]=""; store.Write(updated);
            Check(store.Read().Keys[Mode.Gif]=="" && store.Read().Keys[Mode.RepeatGif]=="","cleared GIF hotkeys stay disabled");
            CheckEditorRendering();
            using var page = new Bitmap(440, 660);
            using (var g = Graphics.FromImage(page))
            {
                g.Clear(Color.White);
                var rng = new Random(110);
                for (int y = 0; y < 660; y++)
                {
                    using var pen = new Pen(Color.FromArgb(rng.Next(20, 240), rng.Next(20, 240), rng.Next(20, 240)));
                    g.DrawLine(pen, 0, y, page.Width, y);
                }
            }
            using (var ink = new InkLayer(page, new Rectangle(20, 10, 400, 210), new Rectangle(0, 0, 600, 500)))
            {
                ink.Down(new Point(ink.Toolbar.Left + ink.Toolbar.Width / 2, 245)); ink.Down(new Point(55, 50)); ink.Move(new Point(150, 120), true);
                using var hidden = ink.Extract();
                Check(hidden.GetPixel(75, 62).ToArgb() == Color.Black.ToArgb(), "in-place redaction");
                ink.Down(new Point(ink.Toolbar.Left + ink.Toolbar.Width * 9 / 14, 245)); using var original = ink.Extract();
                Check(original.GetPixel(75, 62) == page.GetPixel(95, 72), "in-place undo");
            }
            store.History();
            var foreign = Path.Combine(root, "history", "pg-keep.png");
            File.WriteAllText(foreign, "unrelated");
            var ids = new List<string>();
            for (int i = 0; i < 11; i++)
            {
                using var frame = page.Clone(new Rectangle(0, i * 31, 440, 260), PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(frame))
                {
                    using var font = new Font("Segoe UI", 45, FontStyle.Bold);
                    g.DrawString((i + 1).ToString("00"), font, Brushes.Black, 90, 72);
                }
                ids.Add(store.Add(frame));
            }
            Check(!File.Exists(ids[0]) && new Storage(root).History().SequenceEqual(ids.Skip(1).Reverse()), "11 captures, most recent ten on disk after reopen");
            string Save() => Storage.Export(p, "Example", Mode.Region, "png", s => Storage.Encode(page, s, "png", 90));
            p.Pattern = "same";
            string a = Save(), b = Save();
            Check(a != b && File.Exists(a) && File.Exists(b) && b.EndsWith("same_002.png"), "never overwrite existing export");
            string named=Path.Combine(root,"中文 檔名,測試.png");
            File.Copy(a,named);
            Check(UI.FileAction(named,false).FileName==named && UI.FileAction(named,false).UseShellExecute,"open saved image via default viewer");
            Check(UI.FileAction(named,true).Arguments=="/select,\""+named+"\"","select exact file with spaces, commas and Chinese");
            bool missing=false,invalid=false,unsafeFile=false;
            try { UI.FileAction(named+".missing",true); } catch(IOException){missing=true;}
            try { UI.LocalPath("relative"); } catch(IOException){invalid=true;}
            try { UI.FileAction(typeof(UI).Assembly.Location,false); } catch(IOException){unsafeFile=true;}
            Check(missing && invalid && unsafeFile,"missing files, relative paths and executable launch blocked");
            store.Add(page);
            Check(File.Exists(foreign), "unrelated filename untouched");
            Check(File.Exists(a) && File.Exists(b) && !File.Exists(ids[1]), "export unaffected by eviction");
            using (var tall = new Bitmap(5, 4800))
            {
                var narrow = Path.Combine(root, "tall.png");
                tall.Save(narrow, ImageFormat.Png);
                Check(Storage.Thumb(narrow, 230).PixelHeight <= 1000, "tall screenshot thumbnail memory bound");
            }
            using var one = page.Clone(new Rectangle(0, 0, 440, 300), PixelFormat.Format32bppArgb);
            using var two = page.Clone(new Rectangle(0, 180, 440, 300), PixelFormat.Format32bppArgb);
            using var three = page.Clone(new Rectangle(0, 360, 440, 300), PixelFormat.Format32bppArgb);
            using (var st = new Stitcher(one))
            {
                Check(st.Append(one) == 0 && st.Append(three) < 0, "duplicates and non-overlapping frames");
                Check(st.Append(two) == 180 && st.Append(three) == 180, "two scroll offsets");
                using var stitched = st.Combine();
                Check(stitched.Size == page.Size && Enumerable.Range(0, page.Height).All(y => stitched.GetPixel(70, y) == page.GetPixel(70, y)), "pixel-perfect long capture");
            }
            Check(Selection.Between(new Point(200, 150), new Point(2, 5)) == new Rectangle(2, 5, 198, 145), "reverse drag");
            using (var overlay = new Selection(Mode.Region, page, new Rectangle(-225, -25, page.Width, page.Height)))
            {
                using var cut = overlay.Extract(new Rectangle(8, 30, 50, 60));
                Check(cut.Size == new Size(50, 60) && cut.GetPixel(0, 0) == page.GetPixel(8, 30), "frozen crop at negative desktop origin");
            }
            CheckParty(args.Contains("--focus"),root);
            foreach (Tool t in Compat.Values<Tool>().Except(new[] { Tool.Crop, Tool.Eraser, Tool.Party }))
            {
                using var img = new Bitmap(one);
                Point[] pts = [new Point(20, 25), new Point(200, 165)];
                Images.Draw(img, one, t, pts.ToList(), Color.Crimson, 6, "PixelGrab", 1);
                bool changed = false;
                for (int y = 0; y < 190 && !changed; y += 2)
                    for (int x = 1; x < 250 && !changed; x += 2) changed = img.GetPixel(x, y) != one.GetPixel(x, y);
                Check(changed && img.GetPixel(430, 290) == one.GetPixel(430, 290), "editor " + t);
                if (t == Tool.Mask)
                {
                    Check(img.GetPixel(30, 70).ToArgb() == Color.Crimson.ToArgb(), "opaque redaction");
                    Images.Draw(img, one, Tool.Eraser, [new Point(30, 70), new Point(90, 70)], Color.Crimson, 6, "", 1);
                    Check(img.GetPixel(50, 70) == one.GetPixel(50, 70), "erase restores clean pixels");
                }
            }
            foreach (string ext in new[] { "png", "jpg", "bmp" })
            {
                using var buf = new MemoryStream();
                Storage.Encode(one, buf, ext, 90); buf.Position = 0; using var decoded = new Bitmap(buf); Check(decoded.Size == one.Size, "export " + ext);
            }
            using (var scaled = Images.Resize(page, new Size(220, 330))) Check(scaled.Width == 220 && scaled.Height == 330, "resize");
            using var sample = new Bitmap(540, 168);
            using (var graphics = Graphics.FromImage(sample))
            {
                graphics.Clear(Color.White);
                using var font = new Font("Microsoft JhengHei UI", 36, FontStyle.Bold);
                graphics.DrawString("測試文字 12345", font, Brushes.Black, 20, 36);
            }
            if (args.Contains("--ocr"))
            {
                string text = Task.Run(() => Images.ReadText(sample)).GetAwaiter().GetResult();
                Console.WriteLine(text); Check(text.Replace(" ", "").Contains("12345"), "native Windows OCR");
            }
            if (args.Contains("--ui"))
            {
                RenderWizard(root);
                var isolated = new Storage(Path.Combine(root, "capture-flow"));
                var defaults = new Preferences();
                defaults.For(Mode.Region).Copy = false;
                defaults.For(Mode.Region).Reveal = false;
                defaults.For(Mode.Region).FocusAfterCapture = true;
                isolated.Write(defaults);
                int sounds = 0;
                using (var controller = new Controller(isolated, () => sounds++))
                {
                    controller.Output(sample, Mode.Region, "PixelGrabTest");
                    Check(sounds == 1 && !controller.HasShelf,
                        "one background shutter without motion of a hidden shelf");
                    using var received = Storage.Open(isolated.History().Single());
                    Check(received.Size == sample.Size && !controller.Shelf.IsVisible, "controller output to local history, no focus or clipboard changes");
                }
                CheckReview(root, sample); CheckRetry(root, sample);
                using (var stream = new MemoryStream())
                {
                    sample.Save(stream, ImageFormat.Png);
                    stream.Position = 0;
                    var data = Desktop.Payload(sample, stream);
                    Check(data.ContainsImage() && data.GetDataPresent("PNG"), "standard bitmap + PNG clipboard payload");
                }
                var shelf = new Shelf(store, p, _ => { }, () => { }, _ => { });
                Check(!shelf.ShowActivated, "initial history window is nonactivating");
                app.MainWindow = shelf;
                Capture(shelf, root, "shelf");
                CheckShelfActions(shelf);
                var smallShelf = new Shelf(new Storage(store.Root), p.Clone(), _ => { }, () => { }, _ => { })
                    { Width = shelf.MinWidth, Height = shelf.MinHeight };
                Capture(smallShelf, root, "shelf-small");
                CheckShelfActions(smallShelf);
                smallShelf.Exiting = true; smallShelf.Close();
                var prior = store.History();
                shelf.Remove(prior[0]); Check(!File.Exists(prior[0]), "remove one history entry");
                shelf.Restore(); Check(prior.SequenceEqual(store.History()), "undo removal preserves history order");
                p.Compact = true; shelf.RefreshList("十宮格");
                Capture(shelf,root,"shelf-compact");
                p.Compact = false; shelf.RefreshList("已複製");
                var settings = new Settings(p, _ => "", () => { }, TestStartup(root));
                Capture(settings, root, "settings");
                settings.ShowAppearance();
                Capture(settings,root,"appearance");
                CheckAppearance(root);
                CheckPhotoActions(root,sample,args.Contains("--focus"));
                CheckMaintenance(root);
                CheckFeedback(root,sample,args.Contains("--focus"));
                CheckNewUx(root, args.Contains("--focus"));
                var tabs = ((Controls.DockPanel)settings.Content).Children.OfType<Controls.TabControl>().Single();
                Check(tabs.Items.Cast<Controls.TabItem>().Select(x=>x.Header.ToString()).SequenceEqual(new[]{"一般","擷取","外觀"}),"only three settings tabs");
                tabs.SelectedIndex=0;
                Capture(settings,root,"general50");
                tabs.SelectedIndex = 1;
                Capture(settings, root, "capture-settings");
                var pageContent = (Controls.StackPanel)((Controls.ScrollViewer)((Controls.TabItem)tabs.SelectedItem).Content).Content;
                var scenarios = pageContent.Children.OfType<Controls.Primitives.UniformGrid>().Single();
                void Preset(int index) => ((Controls.Button)scenarios.Children[index]).RaiseEvent(new W.RoutedEventArgs(Controls.Primitives.ButtonBase.ClickEvent));
                Check(((Controls.Button)scenarios.Children[2]).Background == UI.Skin.Primary && new Flow().PresetIndex() == 0, "existing auto-save recognized and new flows use direct paste");
                var soundRow = pageContent.Children.OfType<Controls.WrapPanel>().Single();
                Controls.CheckBox SoundOption() => soundRow.Children.OfType<Controls.CheckBox>().Single();
                Check(SoundOption().IsChecked == true && soundRow.Children.OfType<Controls.Button>().Any(b => (string)b.Content == "試聽"),
                    "preset offers default sound and preview");
                Toggle(SoundOption());
                Preset(3);
                Check(SoundOption().IsChecked == false, "switching presets keeps sound muted");
                Toggle(SoundOption());
                Capture(settings, root, "privacy-settings");
                Preset(0); Preset(4); Capture(settings, root, "custom-settings");
                var options = pageContent.Children.OfType<Controls.StackPanel>().Single().Children.OfType<Controls.CheckBox>();
                var display=pageContent.Children.OfType<Controls.DockPanel>().SelectMany(d=>d.Children.OfType<Controls.ComboBox>()).Single(c=>c.Items.Count==4);
                var shake = pageContent.Children.OfType<Controls.CheckBox>().Single(c => (string)c.Content == "小窗取得焦點時輕震一下");
                Check(shake.Visibility == W.Visibility.Collapsed && shake.IsChecked == true, "shake option hidden until focus requested");
                Check(display.IsEnabled && display.SelectedIndex==1, "old profile retains passive history");
                static void Toggle(Controls.CheckBox box)
                {
                    box.IsChecked = !box.IsChecked;
                    box.RaiseEvent(new W.RoutedEventArgs(Controls.Primitives.ButtonBase.ClickEvent));
                }
                
                var edit = options.Single(c => ((string)c.Content).StartsWith("開啟編輯器"));
                display.SelectedIndex=2;
                Check(shake.Visibility == W.Visibility.Visible, "focus reveals shake toggle");
                Capture(settings, root, "focus-settings");
                Toggle(shake);
                display.SelectedIndex=0;
                Check(shake.Visibility == W.Visibility.Collapsed, "no shake option with hidden history");
                Check(display.SelectedIndex==0, "floating notice replaces history focus");
                display.SelectedIndex=2;Toggle(edit);
                Check(!display.IsEnabled, "auto editor takes precedence over history focus");
                Toggle(edit);
                Check(display.IsEnabled && display.SelectedIndex==2, "restoring reveal preserves previous focus choice");
                Check(shake.Visibility == W.Visibility.Visible && shake.IsChecked == false, "restoring focus remembers disabled shake");
                CheckEditorGestures(root);
                CheckObjects(root);
                Capture(new Editor(new Bitmap(sample), p), root, "editor");
                if (args.Contains("--focus"))
                {
                    var before = Desktop.GetForegroundWindow();
                    Console.WriteLine("Foreground available = " + (before != IntPtr.Zero));
                    using (var native = new Bindings())
                    {
                        // Use F23 in place of PrtSc so the real Windows screenshot shortcut is untouched.
                        int printCount = 0;
                        native.PrintScreenPressed += _ => printCount++;
                        Check(Desktop.RegisterHotKey(native.Handle, Bindings.PrintScreenId, 0x4000, 0x86), "reserve wizard slot with alternate test key");
                        var hot = new Preferences { Keys = new() { [Mode.Region] = "Ctrl+Shift+Alt+F8" } };
                        Check(native.Apply(hot) == "", "register alternate test hotkey");
                        SendMessage(native.Handle, 0x312, Bindings.PrintScreenId, 0);
                        Check(printCount == 1 && Desktop.UnregisterHotKey(native.Handle, Bindings.PrintScreenId),
                            "ordinary hotkey updates preserve the wizard registration and dispatch");
                        using (var conflict = new Bindings()) Check(conflict.Apply(hot) != "", "hotkey conflict reported");
                        Mode? received = null;
                        native.Fired += m => received = m;
                        SendMessage(native.Handle, 0x312, 100, 0);
                        Check(received == Mode.Region, "dispatch registered WM_HOTKEY");
                        hot.Keys[Mode.Window] = hot.Keys[Mode.Region];
                        Check(native.Apply(hot) != "", "reject duplicate shortcuts in settings");
                    }
                    using(var gifKeys=new Bindings())
                    {
                        var shortcuts=new Preferences();
                        shortcuts.Keys.Remove(Mode.Region); shortcuts.Keys.Remove(Mode.History);
                        string failure=gifKeys.Apply(shortcuts,true);
                        Console.WriteLine($"GIF shortcuts {shortcuts.Keys[Mode.Gif]} / {shortcuts.Keys[Mode.RepeatGif]} {failure}");
                        if(failure!="")
                        {
                            // A running copy owns both defaults. Verify the conflict and dispatch on isolated keys.
                            Check(failure.Contains("GIF"),"busy GIF shortcut reported");
                            shortcuts.Keys[Mode.Gif]="Ctrl+Shift+Alt+F9";
                            shortcuts.Keys[Mode.RepeatGif]="Ctrl+Shift+Alt+F10";
                            failure=gifKeys.Apply(shortcuts);
                            Console.WriteLine("GIF dispatch test uses isolated F9 and F10 combinations");
                        }
                        Check(failure=="","GIF global shortcut registration");
                        Mode? hit=null;
                        gifKeys.Fired+=m=>hit=m;
                        foreach(var m in new[]{Mode.Gif,Mode.RepeatGif})
                        {
                            SendMessage(gifKeys.Handle,0x312,100+(int)m,0);
                            Check(hit==m,"GIF hotkey dispatch "+m);
                        }
                    }
                    var regionStore=new Storage(Path.Combine(root,"screen75"));
                    var regionPrefs=Preferences.Fresh();
                    regionPrefs.MergeCopies=false;
                    foreach(var m in new[]{Mode.Screen,Mode.Region})
                    {
                        var f=regionPrefs.For(m);
                        f.Copy=false;f.Display=3;f.CaptureSound=false;
                    }
                    regionStore.Write(regionPrefs);
                    var frames=new List<Rectangle>();
                    using(var shot=new Controller(regionStore,()=>{}){GrabFrame=(r,_)=>{
                        frames.Add(r);return new Bitmap(r.Width,r.Height);
                    }})
                    {
                        Rectangle CursorDisplay()=>System.Windows.Forms.Screen.FromPoint(System.Windows.Forms.Cursor.Position).Bounds;
                        void Drain()=>Dispatcher.CurrentDispatcher.Invoke(()=>{},DispatcherPriority.ApplicationIdle);
                        shot.Run(Mode.Region);
                        var expected=CursorDisplay();
                        shot.Run(Mode.Region);
                        Drain();
                        Check(frames.SequenceEqual(new[]{expected}) && regionStore.History().Length==1,"75 rapid second press grabs cursor monitor once before overlay");
                        shot.Run(Mode.Region);Drain();
                        expected=CursorDisplay();
                        shot.Run(Mode.Region);Drain();
                        using var screenImage=Storage.Open(regionStore.History()[0]);
                        Check(frames.Count==2 && regionStore.History().Length==2 && screenImage.Size==expected.Size,"75 second press in overlay uses frozen frame without another grab");
                    }
                    using(var monitor=new Selection(Mode.Region,sample,new Rectangle(-300,-60,540,168),true))
                    {
                        var picked=monitor.Choose();
                        Drag(monitor.Handle,10,10,90,80);
                        Check(!monitor.SelectScreen(new Rectangle(-301,-60,300,168)) && !picked.IsCompleted,"75 reject changed monitor bounds");
                        Check(monitor.SelectScreen(new Rectangle(0,-40,240,148)) && picked.Result==new Rectangle(300,20,240,148),
                            "75 precise overlay selects only requested screen on negative-origin desktop");
                    }
                    using(var quick=new Selection(Mode.Gif,sample,new Rectangle(-15000,-15000,540,168)))
                    {
                        var picked=quick.Choose();
                        Check(!quick.SelectScreen(quick.Bounds) && !picked.IsCompleted,"75 GIF selection ignores full screen shortcut");
                        Drag(quick.Handle,10,10,14,14);
                        Check(!picked.IsCompleted,"ignore accidental tiny GIF drag");
                        Drag(quick.Handle,10,10,220,135);
                        Check(picked.IsCompleted && picked.Result==new Rectangle(10,10,210,125),"GIF mouse release submits immediately");
                    }
                    using(var preciseGif=new Selection(Mode.Gif,sample,new Rectangle(-15000,-15000,540,168),true))
                    {
                        var picked=preciseGif.Choose();
                        Drag(preciseGif.Handle,10,10,220,135);
                        Check(!picked.IsCompleted && preciseGif.Area.Width==210,"advanced GIF keeps adjustment step");
                        SendMessage(preciseGif.Handle,0x312,95,0);
                        Check(picked.IsCompleted && picked.Result.HasValue,"advanced GIF confirms");
                    }
                    using (var select = new Selection(Mode.Region, sample, new Rectangle(-15000, -15000, 540, 168)))
                    {
                        var chosen = select.Choose();
                        Drag(select.Handle, 350, 120, 5, 10);
                        Check(chosen.Status == TaskStatus.RanToCompletion && chosen.Result == new Rectangle(5, 10, 345, 110), "native overlay message drag, no screen capture");
                    }
                    using (var adjust = new Selection(Mode.Region, sample, new Rectangle(-15000,-15000,540,168),true))
                    {
                        var chosen = adjust.Choose();
                        Drag(adjust.Handle, 20,20,21,21);
                        Check(!chosen.IsCompleted && adjust.Area.IsEmpty, "ignore tiny selection");
                        Drag(adjust.Handle, 20,20,260,100);
                        using (var preview = new Bitmap(540,168))
                        {
                            adjust.DrawToBitmap(preview, new Rectangle(0,0,540,168));
                            preview.Save(Path.Combine(root, "precise-overlay.png"));
                        }
                        Check(!chosen.IsCompleted && adjust.Area.Width == 240, "precise mode pauses before output");
                        Drag(adjust.Handle,260,100,300,110);
                        Drag(adjust.Handle,100,50,110,55);
                        SendMessage(adjust.Handle,0x312,93,0);
                        SendMessage(adjust.Handle,0x312,95,0);
                        Check(chosen.Status == TaskStatus.RanToCompletion && chosen.Result == new Rectangle(31,25,280,90), "resize move nudge confirm");
                    }
                    using (var direct = new Selection(Mode.Mark, sample, new Rectangle(-15000,-15000,540,168)))
                    {
                        var chosen = direct.Choose();
                        Drag(direct.Handle,20,10,510,106);
                        Drag(direct.Handle,50,26,270,65);
                        using (var preview = new Bitmap(540,168))
                        {
                            direct.DrawToBitmap(preview, new Rectangle(0,0,540,168));
                            preview.Save(Path.Combine(root, "ink-overlay.png"));
                        }
                        SendMessage(direct.Handle,0x312,88,0);
                        Check(!chosen.IsCompleted && direct.PendingMarks.Length == 1, "one Esc preserves existing inline ink");
                        Drag(direct.Handle,415,130,415,130);
                        Check(chosen.Status == TaskStatus.RanToCompletion && direct.OpenEditor && direct.MarkedResult == null,
                            "inline edit opens with the clean source");
                        using var clean = direct.Extract(chosen.Result!.Value);
                        using var model = new EditorDocument(new Bitmap(clean));
                        model.Add(direct.PendingMarks.Single());
                        Check(model.Pick(new Point(30,16))?.Mark.Tool == Tool.Arrow, "inline arrow remains selectable");
                    }
                    using (var cancel = new Selection(Mode.Region, sample, new Rectangle(-15000, -15000, 540, 168)))
                    {
                        var chosen = cancel.Choose(); SendMessage(cancel.Handle, 0x204, 0, 0);
                        Check(chosen.Status == TaskStatus.RanToCompletion && chosen.Result == null, "native right-click cancellation");
                    }
                    shelf.Reveal(); shelf.Hide(); shelf.Reveal();
                    System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                    Check(before != IntPtr.Zero && before == Desktop.GetForegroundWindow(), "foreground unchanged after initial reveal and re-show");
                    shelf.Hide();
                    var active = defaults.For(Mode.Region);
                    active.Reveal = true;
                    isolated.Write(defaults);
                    using var focused = new Controller(isolated, () => sounds++);
                    focused.Output(sample, Mode.Region, "passive", requested: active with { FocusAfterCapture = false });
                    Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                    Check(sounds == 2 && Desktop.GetForegroundWindow() == before &&
                        ((ShelfPanel)focused.Shelf.Content).RenderTransform is not W.Media.TranslateTransform, "passive capture plays shutter without moving or stealing focus");
                    focused.Shelf.Hide();
                    for (int i = 0; i < 2; i++)
                    {
                        SimulateCaptureHotkey();
                        using var select = new Selection(Mode.Region, sample, new Rectangle(-15000, -15000, 540, 168));
                        var chosen = select.Choose();
                        Drag(select.Handle, 350, 120, 5, 10);
                        using var selected = select.Extract(chosen.Result!.Value);
                        focused.Output(selected, Mode.Region, "PixelGrabTest", requested: active with { ShakeOnFocus = i == 0, CaptureSound = i != 0 });
                        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                        var hwnd = new W.Interop.WindowInteropHelper(focused.Shelf).Handle;
                        Check(Desktop.GetForegroundWindow() == hwnd && focused.Shelf.IsActive, "capture activates history " + (i + 1));
                        bool moved = ((ShelfPanel)focused.Shelf.Content).RenderTransform is W.Media.TranslateTransform;
                        Check(moved == (i == 0 && W.SystemParameters.ClientAreaAnimation) && sounds == 2 + i, "focus motion and sound are independent " + (i + 1));
                        if (moved)
                        {
                            var offset = (W.Media.TranslateTransform)((ShelfPanel)focused.Shelf.Content).RenderTransform;
                            Desktop.GetWindowRect(hwnd, out var origin);
                            var frame = new DispatcherFrame();
                            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
                            double peak = Math.Abs(offset.X);
                            offset.Changed += (_, _) => peak = Math.Max(peak, Math.Abs(offset.X));
                            timer.Tick += (_, _) => frame.Continue = false;
                            timer.Start();
                            try { Dispatcher.PushFrame(frame); }
                            finally { timer.Stop(); }
                            Check(peak > 0 && peak <= 4 && offset.X == 0 && Desktop.GetWindowRect(hwnd, out var after)
                                && after.Bounds == origin.Bounds, "focused shelf shakes and settles in place");
                        }
                        var latest = W.Input.Keyboard.FocusedElement as Controls.Button;
                        Check(latest != null && focused.Shelf.Latest == latest,
                            "keyboard focus lands on newest thumbnail " + (i + 1));
                        if (i == 1)
                        {
                            var enter = new W.Input.KeyEventArgs(W.Input.Keyboard.PrimaryDevice,
                                W.PresentationSource.FromVisual(focused.Shelf), Environment.TickCount, W.Input.Key.Enter)
                                { RoutedEvent = W.Input.Keyboard.PreviewKeyDownEvent };
                            latest!.RaiseEvent(enter);
                            var editor = app.Windows.OfType<Editor>().FirstOrDefault(w => w.IsVisible);
                            Check(editor != null, "Enter opens the focused capture in the editor");
                            editor!.Close();
                        }
                        focused.Shelf.Hide();
                    }
                    using(var home=new Controller(regionStore,()=>throw new Exception("Home must not trigger shutter"))
                        { GrabFrame=(r,_)=>new Bitmap(r.Width,r.Height) })
                    {
                        var priorShots=regionStore.History();
                        SimulateCaptureHotkey();
                        home.Run(Mode.Region);
                        Dispatcher.CurrentDispatcher.Invoke(()=>{},DispatcherPriority.ApplicationIdle);
                        var overlay=System.Windows.Forms.Application.OpenForms.OfType<Selection>().Single();
                        SendMessage(overlay.Handle,0x312,Selection.HomeId,0);
                        Dispatcher.CurrentDispatcher.Invoke(()=>{},DispatcherPriority.ApplicationIdle);
                        Check(home.Shelf.IsActive && home.Shelf.IsVisible && home.Shelf.Latest?.IsKeyboardFocused==true &&
                            priorShots.SequenceEqual(regionStore.History()), "Home opens and focuses PixelGrab without adding a capture");
                        var handle=new W.Interop.WindowInteropHelper(home.Shelf).Handle;
                        Check(Desktop.RegisterHotKey(handle,Selection.HomeId,0x4000,0x24),"Home released after overlay closes");
                        Desktop.UnregisterHotKey(handle,Selection.HomeId);
                        home.Shelf.Hide();
                    }
                    using(var marked=new Selection(Mode.Mark,sample,new Rectangle(-15000,-15000,540,168)))
                    {
                        var task=marked.Choose();
                        Drag(marked.Handle,20,10,510,106);
                        Drag(marked.Handle,50,26,270,65);
                        SendMessage(marked.Handle,0x312,Selection.HomeId,0);
                        Check(!task.IsCompleted && marked.PendingMarks.Length==1,"Home protects unsaved annotations");
                        SendMessage(marked.Handle,0x312,Selection.HomeId,0);
                        Check(task.IsCompleted && task.Result==null && marked.HomeRequested,"second Home confirms without output");
                    }
                    CheckEditorFocus();
                    CheckCloseProtection(root);
                    CheckThemedWindows(root);
                    CheckLoginWindow(root);
                }
            }
            if (args.Contains("--media")) {CheckStudio(root,args.Contains("--focus")); Task.Run(() => CheckMedia(root)).GetAwaiter().GetResult();}
            Console.WriteLine($"OK {assertions} checks");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
    static void Capture(W.Window w, string dir, string name)
    {
        var element = (W.FrameworkElement)w.Content;
        element.Measure(new W.Size(w.Width, w.Height)); element.Arrange(new W.Rect(0, 0, w.Width, w.Height)); element.UpdateLayout();
        var drawing = new System.Windows.Media.DrawingVisual();
        using (var painter = drawing.RenderOpen())
        {
            painter.DrawRectangle(w.Background, null, new W.Rect(0, 0, w.Width, w.Height));
        }
        var frame = new RenderTargetBitmap((int)w.Width, (int)w.Height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        frame.Render(drawing); frame.Render(element);
        var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(frame));
        using var f = File.Create(Path.Combine(dir, name + ".png")); enc.Save(f);
        Check(f.Length > 1900, "WPF render " + name);
    }
    static Task CheckMedia(string root)
    {
        string file = Path.Combine(root, "sample.gif");
        using (var stream = File.Create(file))
        {
            var gif = new GifWriter(stream);
            for (int i = 0; i < 12; i++)
            {
                using var frame = new Bitmap(321, 151, PixelFormat.Format32bppRgb);
                using var g = Graphics.FromImage(frame);
                g.Clear(i % 2 == 0 ? Color.Red : Color.Blue);
                g.FillRectangle(Brushes.White, i*10, 40, 20, 40);
                gif.Add(frame, i*100);
            }
            gif.Finish(1200);
        }
        using var input = File.OpenRead(file);
        var decoded = new GifBitmapDecoder(input, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        Check(decoded.Frames.Count == 12 && decoded.Frames.All(f => f.PixelWidth == 321 &&
            (ushort)((BitmapMetadata)f.Metadata).GetQuery("/grctlext/Delay") == 10), "animated GIF frame count, dimensions and delays");
        using var clip = Image.FromFile(file);
        clip.SelectActiveFrame(FrameDimension.Time,11);
        Check(((Bitmap)clip).GetPixel(0,0).B > 200, "GIF final palette decodes");
        var prefs = new Preferences { Folder = Path.Combine(root,"gif-output") };
        var stop = new TaskCompletionSource<bool>();
        int frames = 0;
        Bitmap Grab()
        {
            if (++frames == 4) stop.SetResult(true);
            return new Bitmap(101, 62, PixelFormat.Format32bppRgb);
        }
        var recorded = Storage.Export(prefs,"test",Mode.Gif,"gif",s =>
            Recorder.Record(s,Grab,stop.Task,new Progress<TimeSpan>()));
        using var played = Image.FromFile(recorded);
        Check(frames == 4 && played.GetFrameCount(FrameDimension.Time) == 1, "stop merges repeated frames");
        bool cancelled = false;
        try { Storage.Export(prefs,"test",Mode.Gif,"gif",s =>
            Recorder.Record(s,Grab,Task.FromResult(false),new Progress<TimeSpan>())); }
        catch (OperationCanceledException) { cancelled = true; }
        Check(cancelled && Directory.GetFiles(prefs.Folder).Length == 1, "cancel leaves no partial GIF");
        return Task.CompletedTask;
    }

    static void Benchmark(string root,bool first,bool tips)
    {
        var store = new Storage(root);
        File.WriteAllText(Path.Combine(root,"settings.json"), """{"Keys":{"Region":"Ctrl+Shift+Alt+F8","Gif":"Ctrl+Shift+Alt+F9","RepeatGif":"Ctrl+Shift+Alt+F10"}}""");
        using var controller = new Controller(store, () => {});
        controller.Start(atLogin:true);
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        Console.WriteLine($"Startup to controller ready {(DateTime.Now-process.StartTime).TotalMilliseconds:F0} ms");
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        var frame = new DispatcherFrame();
        timer.Tick += (_,_) => frame.Continue = false;
        var idle = process.TotalProcessorTime;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        timer.Start(); Dispatcher.PushFrame(frame); timer.Stop();
        process.Refresh();
        Console.WriteLine($"Idle RSS {process.WorkingSet64/1048576.0:F1} MiB, private {process.PrivateMemorySize64/1048576.0:F1} MiB, CPU time {(process.TotalProcessorTime-idle).TotalMilliseconds:F1} ms in {watch.ElapsedMilliseconds} ms on {Environment.ProcessorCount} logical cores");
        using var sample = new Bitmap(1920,1080);
        using (var g = Graphics.FromImage(sample)) g.Clear(Color.CornflowerBlue);
        for (int i=0; i<4; i++)
        {
            watch.Restart();
            using var overlay = new Selection(Mode.Region, sample, new Rectangle(-15000,-15000,1920,1080));
            var chosen = overlay.Choose();
            // Render the offscreen synthetic form synchronously. Pumping the idle queue
            // can run the display-change timer, which correctly rejects fictitious bounds.
            overlay.Update();
            long ready = watch.ElapsedMilliseconds;
            Drag(overlay.Handle,10,10,1290,730);
            watch.Restart();
            using var area = overlay.Extract(chosen.Result!.Value);
            using var png = new MemoryStream();
            area.Save(png, ImageFormat.Png); png.Position = 0;
            Desktop.Payload(area,png);
            long payload = watch.ElapsedMilliseconds;
            controller.Output(area,Mode.Region,"bench",requested:new Flow { Copy=false, CaptureSound=false,Display=tips?0:1 });
            long output=watch.ElapsedMilliseconds;
            Dispatcher.CurrentDispatcher.Invoke(() => {},DispatcherPriority.ApplicationIdle);
            Console.WriteLine($"Synthetic overlay {ready} ms, payload {payload} ms, including history {watch.ElapsedMilliseconds} ms");
            if(first)
            {
                Console.WriteLine($"First output {output} ms, UI drain {watch.ElapsedMilliseconds-output} ms");
                controller.Shelf.Exiting=true;controller.Shelf.Close();
                return;
            }
            if(tips)controller.TipWindow?.Dismiss();else controller.Shelf.Hide();
        }
        if(tips)return;
        for (int i=0; i<6; i++) store.Add(sample);
        controller.Shelf.RefreshList("benchmark");
        var gallery = (ShelfPanel)controller.Shelf.Content;
        gallery.Peek(1); gallery.EndPeek();
        watch.Restart();
        for (int i=0;i<100;i++) { gallery.Peek(1+i%9); gallery.EndPeek(); }
        Console.WriteLine($"100 cached preview swaps (no render) {watch.Elapsed.TotalMilliseconds:F1} ms");
        controller.Shelf.Exiting = true; controller.Shelf.Close();
    }
}
