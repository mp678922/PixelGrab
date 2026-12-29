using System;
using System.Drawing;
using System.Linq;
using System.IO;
using PixelGrab;
using W = System.Windows;
using C = System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Controls.Primitives;

internal static partial class Checks
{
    static void CheckShelf60(string root)
    {
        var store=new Storage(Path.Combine(root,"ux60"));
        var prefs=new Preferences();
        Check(prefs.MergeCopies && !prefs.Dodge,"V60 safe defaults");
        using var img=new Bitmap(42,42);
        store.Add(img,true);var same=store.Add(img,true);
        Check(store.History().Single()==same,"V60 merge consecutive identical PNGs");
        img.SetPixel(10,10,Color.Orange);
        string source=store.Add(img,true);
        Check(store.History().Length==2,"V60 different PNG retained");
        var version=store.AddVersion(img,source);
        var lib=new Library(new Storage(store.Root));
        Check(lib.List(Kind.All).First() is {Versions:2} latest && latest.Value==version && lib.List(Kind.Photo).Length==3,"V60 persistent groups expand to all versions");
        var shelf=new Shelf(store,prefs,_=>{},()=>{},_=>{});
        var panel=(ShelfPanel)shelf.Content;
        shelf.HandleShelfKey(W.Input.Key.Right,W.Input.ModifierKeys.None,false);
        Check(panel.Selected==1,"V60 arrow selects displayed photo");
        shelf.HandleShelfKey(W.Input.Key.Delete,W.Input.ModifierKeys.None,false);
        Check(store.History().Length==2,"V60 Delete removes selected photo");
        shelf.HandleShelfKey(W.Input.Key.Z,W.Input.ModifierKeys.Control,false);
        Check(store.History().Length==3,"V60 Ctrl Z restores removed photo");
        shelf.Exiting=true;shelf.Close();
        var orig=lib.Add(Kind.Text,"hello",false);orig.Value="edited";
        lib.Add(Kind.Text,"hello",false);lib.Add(Kind.Text,"hello",false);
        Check(lib.List(Kind.Text).Length==2 && lib.List(Kind.Text)[1].Value=="edited","V60 OCR dedup protects edits");
        lib.Add(Kind.Color,"#AA1100",false);lib.Add(Kind.Color,"#AA1100",false);
        lib.Add(Kind.Color,"#AA1100",false,palette:["#AA1100","#334477","#AABBDD"]);
        Check(lib.List(Kind.Color).Length==2 && new Library(store).List(Kind.Color)[0].Palette?.Length==3,"V60 palettes persist and singles dedup");
        shelf=new Shelf(store,prefs,_=>{},()=>{},_=>{});
        Capture(shelf,root,"palette60");
        shelf.HandleShelfKey(W.Input.Key.Delete,W.Input.ModifierKeys.None,false);
        shelf.HandleShelfKey(W.Input.Key.Z,W.Input.ModifierKeys.Control,false);
        Check(new Library(store).List(Kind.Color)[0].Palette?.Length==3,"V60 palette remove and restore");
        shelf.Exiting=true;shelf.Close();
        var work=new Rectangle(-1440,0,1440,900);var rect=new Rectangle(-900,200,540,420);
        var avoid=Shelf.AvoidArea(rect,rect,work);
        Check(!avoid.IntersectsWith(rect) && work.Contains(avoid) && Shelf.AvoidArea(rect,work,work)==rect,"V60 dodge on negative monitor and no room");
    }
    static void CheckAppearance(string root)
    {
        CheckShelf60(root);
        var source = new Storage(Path.Combine(root, "appearance-storage"));
        Directory.CreateDirectory(source.Root);
        string file = Path.Combine(source.Root, "settings.json");
        File.WriteAllText(file, "{\"Width\":492,\"Height\":246,\"Compact\":true,\"Precise\":true}");
        var old = source.Read();
        Check(old is { PixelColor: PixelColor.Matcha, Compact: true, Precise: true, Width: 492, Height: 246 },
            "old profiles default to matcha without changing geometry or behaviour");
        File.WriteAllText(file, "{\"ShelfStyle\":111,\"PixelColor\":-8,\"AutoCopyEdits\":true}");
        Check(source.Read() is { PixelColor: PixelColor.Matcha, AutoCopyEdits: true },
            "unrecognized appearance does not discard other preferences");
        File.WriteAllText(file, """{"ShelfStyle":2,"PixelColor":3,"Width":512,"Actions":{"Region":{"FocusAfterCapture":true}}}""");
        var migrated = source.Read();
        Check(migrated.PixelColor == PixelColor.Soda && migrated.Width == 512 && migrated.For(Mode.Region).FocusAfterCapture,
            "retired layout preserves pixel palette, geometry and workflow");
        var art = new BitmapImage(new Uri("pack://application:,,,/PixelGrab;component/ShelfSample.png"));
        for (int i = 9; i >= 0; i--)
        {
            var bmp = new CroppedBitmap(art, i == 0 ? new W.Int32Rect(0, 0, 810, 365) : new W.Int32Rect((i - 1) * 90, 365, 90, 90));
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using var buffer = new MemoryStream();
            enc.Save(buffer); buffer.Position = 0;
            using var sample = new Bitmap(buffer);
            source.Add(sample);
        }
        var history = source.History();
        bool logoClicked = false;
        var p = new Preferences();
        Mode? capture = null;
        var empty = new Shelf(new Storage(Path.Combine(root, "empty-history")), p.Clone(), m => capture = m, () => { }, _ => { });
        Capture(empty, root, "shelf-empty");
        Click(((ShelfPanel)empty.Content).Gallery.Children.OfType<C.Button>().Single());
        Check(capture == Mode.Region && empty.Latest == null, "empty matcha shelf starts region capture");
        void CheckHeader(ShelfPanel view)
        {
            var brand=view.Header.Children.OfType<C.TextBlock>().Single();
            var buttons=view.Header.Children.OfType<C.Button>().ToArray();
            var snap=buttons.Single(x=>W.Automation.AutomationProperties.GetName(x)=="截圖");
            var title=new C.TextBlock {Text=brand.Text,FontFamily=brand.FontFamily,FontWeight=brand.FontWeight,FontSize=brand.FontSize};
            title.Measure(new W.Size(double.PositiveInfinity,double.PositiveInfinity));
            Check(buttons.Length==5 && brand.Text=="PixelGrab" && brand.ActualWidth>=title.DesiredSize.Width &&
                snap.TranslatePoint(new W.Point(),view.Header).X-brand.TranslatePoint(new W.Point(),view.Header).X>=title.DesiredSize.Width+7,
                "full PixelGrab title with spacing and no GIF header button at "+view.ActualWidth);
        }
        CheckHeader((ShelfPanel)empty.Content);
        var entries=empty.ModeMenu().Items.OfType<C.MenuItem>().ToArray();
        Check(entries.Length==7 && entries.Take(6).Select(x=>(Mode)x.Tag).SequenceEqual(new[]{Mode.Window,Mode.Screen,Mode.Scroll,Mode.Gif,Mode.Ocr,Mode.Color}),"six primary capture choices");
        var commands=entries.Take(6).Concat(entries.Last().Items.OfType<C.MenuItem>().Where(x=>x.Tag is Mode)).ToArray();
        Check(commands.Length==11 && commands.Select(x=>(Mode)x.Tag).Distinct().Count()==11,"all secondary capture commands accessible");
        foreach(var command in commands)
        {
            command.RaiseEvent(new W.RoutedEventArgs(C.MenuItem.ClickEvent));
            Check(capture==(Mode)command.Tag,"menu invokes "+command.Tag);
        }
        using(var host=new Controller(new Storage(Path.Combine(root,"menu50"))))
            Check(host.TrayMenu.Items.OfType<System.Windows.Forms.ToolStripMenuItem>().Count()==7 && !host.HasShelf,"seven tray commands keep lazy loading");
        empty.Exiting = true; empty.Close();
        var shelf = new Shelf(source, p, _ => { }, () => { }, _ => { }, () => logoClicked = true);
        static void Click(C.Button b) => b.RaiseEvent(new W.RoutedEventArgs(ButtonBase.ClickEvent));
        Click(((ShelfPanel)shelf.Content).Header.Children.OfType<C.Button>().First());
        Check(logoClicked, "click brand icon opens appearance");
        var settings = new Settings(p, n => { source.Write(n); shelf.Apply(n); return ""; }, () => { }, TestStartup(root));
        settings.ShowAppearance();
        var tabs = ((C.DockPanel)settings.Content).Children.OfType<C.TabControl>().Single();
        var page = (C.StackPanel)((C.ScrollViewer)((C.TabItem)tabs.SelectedItem).Content).Content;
        var groups = page.Children.OfType<UniformGrid>().ToArray();
        var preview = page.Children.OfType<C.Viewbox>().Single();
        Check(groups.Length == 1 && groups[0].Children.Count == 8, "only the eight pixel palettes are selectable");
        var reset = ((C.DockPanel)page.Children[0]).Children.OfType<C.Button>().Single();
        void Select(PixelColor color) => Click((C.Button)groups[0].Children[(int)color]);
        Select(PixelColor.Neon);
        Check(((ShelfPanel)preview.Child).Skin == ShelfSkin.Get(PixelColor.Neon)
            && settings.Background == ShelfSkin.Get(PixelColor.Neon).Paper && UI.Skin == ShelfSkin.Get(PixelColor.Matcha),
            "settings and preview change together without switching live palette");
        Click(reset);
        Check(((ShelfPanel)preview.Child).Skin == ShelfSkin.Pixels[(int)PixelColor.Matcha], "reset returns to matcha");
        using var image = new Bitmap(art.PixelWidth, 365);
        using (var stream = W.Application.GetResourceStream(new Uri("pack://application:,,,/PixelGrab;component/ShelfSample.png")).Stream)
        using (var poster = new Bitmap(stream))
        using (var brush = Graphics.FromImage(image)) brush.DrawImageUnscaled(poster, 0, 0);
        var editor = new Editor(new Bitmap(image), p);
        editor.Select(Tool.Arrow);
        Capture(editor, root, "workbench-matcha");
        Select(PixelColor.Abyss);
        Capture(settings, root, "choose-abyss");
        Check(p.PixelColor == PixelColor.Matcha && ((ShelfPanel)shelf.Content).Skin == ShelfSkin.Pixels[(int)PixelColor.Matcha],
            "preview isolated from live shelf");
        var save = ((C.DockPanel)settings.Content).Children.OfType<C.DockPanel>().Single().Children.OfType<C.Button>()
            .Single(b => b.Content as string == "套用設定");
        Click(save);
        Check(source.Read().PixelColor == PixelColor.Abyss && ((ShelfPanel)shelf.Content).Skin == ShelfSkin.Pixels[(int)PixelColor.Abyss],
            "applying settings updates shelf and survives restart");
        Check(editor.Background == ShelfSkin.Get(PixelColor.Abyss).Paper && !editor.NeedsProtection, "open editor receives applied palette with no document edit");
        Capture(editor, root, "workbench-abyss");
        foreach (var c in Compat.Values<PixelColor>())
        {
            p.PixelColor = c; p.Compact = false;
            source.Write(p);
            var read = source.Read();
            Check(read.PixelColor == c && !File.ReadAllText(file).Contains("ShelfStyle"), "saved appearance " + c);
            shelf.Width = 548; shelf.Height = 313; shelf.Apply(read);
            var panel = (ShelfPanel)shelf.Content;
            panel.SetNote("810 × 365 px  ·  已複製");
            string id = c.ToString();
            Capture(shelf, root, "theme-" + id);
            Check(panel.Skin == ShelfSkin.Get(c) && panel.Tiles.Children.Count == 10 && panel.Tiles.Rows == 2,
                "theme gallery " + id);
            Check(ShelfSkin.Ratio(panel.Skin.Header, panel.Skin.Title) >= 4.5
                && ShelfSkin.Ratio(panel.Skin.Primary, panel.Skin.OnPrimary) >= 4.5
                && ShelfSkin.Ratio(panel.Skin.Capture, panel.Skin.OnCapture) >= 4.5
                && ShelfSkin.Ratio(panel.Skin.ButtonFace, panel.Skin.Text) >= 4.5
                && ShelfSkin.Ratio(panel.Skin.Footer, panel.Skin.Text) >= 4.5, "readable colours " + id);
            CheckShelfActions(shelf);
            Check(editor.Background == panel.Skin.Paper && new[] { panel.Skin.Paper, panel.Skin.ButtonFace }.All(bg =>
                ShelfSkin.Ratio(panel.Skin.Accent, bg) >= 4.5 && ShelfSkin.Ratio(panel.Skin.Muted, bg) >= 4.5),
                "editor and readable secondary labels " + id);
            if (c != PixelColor.Matcha) continue;
            shelf.Height = 422;
            panel.SelectPhoto(4);
            Capture(shelf, root, "gallery-selected");
            var pinned = panel.Latest!.Content;
            panel.Peek(2);
            Capture(shelf, root, "gallery-peek");
            Check(panel.Selected == 4 && panel.Peeking == 2 && pinned != panel.Latest.Content, "hover does not change selection");
            panel.EndPeek();
            Check(pinned == panel.Latest.Content && panel.Peeking < 0, "leave restores selected preview");
            panel.SelectPhoto(0);
            shelf.Width = 340; shelf.Height = shelf.MinHeight;
            Capture(shelf, root, "theme-small-" + id);
            CheckHeader(panel);
            panel.SetNote("810 × 365 px  ·  已複製、保留、存檔",history[0]);
            Capture(shelf,root,"open-saved");
            var names=panel.Latest!.ContextMenu.Items.OfType<C.MenuItem>().Select(x=>x.Header as string);
            Check(names.Contains("開啟暫存圖片") && names.Contains("開啟暫存位置"),"photo preview exposes explicit temporary paths");
            panel.Peek(1);panel.EndPeek();
            CheckShelfActions(shelf);
            shelf.Remove(history[0]);
            Capture(shelf, root, "theme-small-undo");
            Click(((ShelfPanel)shelf.Content).Undo);
            panel = (ShelfPanel)shelf.Content;
            Capture(shelf, root, "theme-small-restored");
            Check(history.SequenceEqual(source.History()), "undo from themed shelf restores original order");
            Check(shelf.Latest!.ActualWidth > 85 && shelf.Latest.ActualHeight > 45 && panel.Tiles.ActualHeight > 20,
                "visible thumbnails at minimum window size " + id);
            Click(panel.LayoutToggle);
            var compact = (ShelfPanel)shelf.Content;
            Check(compact.Tiles.Children.Count == 10 && compact.Latest != null && compact.Actions.Children.Count == 3,
                "ten-tile view " + id);
        }
        editor.Discard();
        UI.ApplyPalette(PixelColor.Matcha);
        Check(history.SequenceEqual(source.History()), "appearance changes preserve all history");
        shelf.Exiting = true; shelf.Close();
    }

    static void CaptureFrame(string root, W.Window w, string name)
    {
        w.UpdateLayout();
        var element = (W.FrameworkElement)w.Template.FindName("Frame", w);
        var close = (C.Button)w.Template.FindName("Close", w);
        Check(close.IsEnabled && close.IsVisible && element.ActualWidth >= w.Width - 4, "functional caption " + name);
        var bitmap = new RenderTargetBitmap((int)element.ActualWidth, (int)element.ActualHeight, 96, 96, W.Media.PixelFormats.Pbgra32);
        bitmap.Render(element);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(Path.Combine(root, name + ".png"));
        enc.Save(file);
    }

    static void CheckThemedWindows(string root)
    {
        void Show(W.Window w)
        {
            w.WindowStartupLocation = W.WindowStartupLocation.Manual;
            w.Left = -15000; w.Top = -15000;
            w.ShowActivated = false; w.ShowInTaskbar = false;
            w.Show();
            w.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }

        var p = new Preferences();
        using var asset = W.Application.GetResourceStream(new Uri("pack://application:,,,/PixelGrab;component/ShelfSample.png")).Stream;
        using var poster = new Bitmap(asset);
        var editor = new Editor(poster.Clone(new Rectangle(0,0,810,365), poster.PixelFormat), p);
        editor.Select(Tool.Arrow);
        Show(editor);
        CaptureFrame(root, editor, "pixel-editor");
        var host=new Shelf(new Storage(Path.Combine(root,"submenu-test")),p,_=>{},()=>{},_=>{});
        var menu=host.ModeMenu();
        menu.Placement=PlacementMode.AbsolutePoint;
        menu.HorizontalOffset=20;menu.VerticalOffset=20;
        menu.IsOpen=true;
        try
        {
            menu.UpdateLayout();
            var sub=menu.Items.OfType<C.MenuItem>().Last();
            sub.IsSubmenuOpen=true;
            menu.Dispatcher.Invoke(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            var popup=(Popup)sub.Template.FindName("PART_Popup",sub);
            Check(popup.IsOpen && sub.Items.OfType<C.MenuItem>().All(x=>x.IsVisible && x.ActualWidth>30),"advanced submenu actually displays every command");
            void RenderMenu(W.FrameworkElement element,string name)
            {
                var bmp=new RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth),(int)Math.Ceiling(element.ActualHeight),96,96,W.Media.PixelFormats.Pbgra32);
                bmp.Render(element);
                var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
                using var stream=File.Create(Path.Combine(root,name+".png")); png.Save(stream);
            }
            RenderMenu(menu,"menu50");
            RenderMenu((W.FrameworkElement)popup.Child,"extra50");
        }
        finally { menu.IsOpen=false;host.Exiting=true;host.Close(); }
        void Click(ButtonBase b)=>b.RaiseEvent(new W.RoutedEventArgs(ButtonBase.ClickEvent));
        void Stage(bool save)
        {
            Preferences? result=null;
            var original=new Preferences {Folder=root};
            var dialog=new Settings(original,chosen=>{ result=chosen;return "";},()=>{},TestStartup(root));
            Show(dialog);
            var dock=(C.DockPanel)dialog.Content;
            var pages=dock.Children.OfType<C.TabControl>().Single();
            C.StackPanel Current()=>(C.StackPanel)((C.ScrollViewer)((C.TabItem)pages.SelectedItem).Content).Content;
            var sound=Current().Children.OfType<C.WrapPanel>().SelectMany(row=>row.Children.OfType<C.CheckBox>()).Single();
            sound.IsChecked=false;Click(sound);
            pages.SelectedIndex=1;
            var one=Current().Children.OfType<C.WrapPanel>().SelectMany(row=>row.Children.OfType<C.CheckBox>()).Single();
            Check(one.IsChecked==false,"global mute updates capture choice");
            one.IsChecked=true;Click(one);
            Check(sound.IsChecked==null,"mixed sound preferences visible");
            var setup=Current().Children.OfType<C.Button>().Single();
            dialog.Dispatcher.BeginInvoke(new Action(()=>
            {
                var child=W.Application.Current.Windows.OfType<RecordingSetup>().Single(w=>w.IsVisible);
                var body=(C.DockPanel)child.Content;
                var panel=(C.StackPanel)body.Children.OfType<C.ScrollViewer>().Single().Content;
                Click(panel.Children.OfType<UniformGrid>().Single().Children.OfType<C.Button>().First());
                Click(body.Children.OfType<C.StackPanel>().Single().Children.OfType<C.Button>().Last());
            }));
            Click(setup);
            Check(dialog.RecordingEdited && original.Recording.Fps==10 && setup.Content.ToString()!.Contains("6 FPS"),"GIF draft changes without touching the original");
            Click(dock.Children.OfType<C.DockPanel>().Single().Children.OfType<C.Button>().Single(b=>b.Content as string==(save?"套用設定":"取消")));
            Check(save ? result?.Recording.Fps==6 && result.For(Mode.Region).CaptureSound && !result.For(Mode.Window).CaptureSound : result==null,"settings stage and "+(save?"apply":"cancel"));
        }
        Stage(false); Stage(true);
        var settings = new Settings(p, next => { UI.ApplyPalette(next.PixelColor); return ""; }, () => {}, TestStartup(root));
        settings.ShowAppearance();
        Show(settings);
        CaptureFrame(root, settings, "pixel-settings");
        var tabs = ((C.DockPanel)settings.Content).Children.OfType<C.TabControl>().Single();
        var page = (C.StackPanel)((C.ScrollViewer)((C.TabItem)tabs.SelectedItem).Content).Content;
        var colors = page.Children.OfType<UniformGrid>().Single();
        var choice = (C.Button)colors.Children[(int)PixelColor.Abyss];
        choice.RaiseEvent(new W.RoutedEventArgs(ButtonBase.ClickEvent));
        CaptureFrame(root, settings, "pixel-settings-abyss");
        Check(editor.Background == UI.Skin.Paper && settings.Background != UI.Skin.Paper, "live preview isolated on real windows");
        settings.Width = settings.MinWidth;
        CaptureFrame(root, settings, "pixel-settings-narrow");
        tabs.SelectedIndex = 1;
        CaptureFrame(root, settings, "pixel-settings-capture");
        var scrolling = (C.ScrollViewer)((C.TabItem)tabs.SelectedItem).Content;
        var advanced = ((C.StackPanel)scrolling.Content).Children.OfType<C.Expander>().Last();
        Check(!advanced.IsExpanded, "advanced preferences collapsed by default");
        advanced.IsExpanded = true;
        settings.UpdateLayout();
        scrolling.ScrollToEnd();
        settings.UpdateLayout();
        Check(scrolling.VerticalOffset > 0, "scrolling reaches capture settings on a narrow window");
        W.SystemCommands.CloseWindowCommand.Execute(null, settings);
        Check(!settings.IsVisible && editor.Background == ShelfSkin.Get(PixelColor.Matcha).Paper, "caption close cancels palette preview");
        var wizard = new PrintScreenWizard(new PrintScreenControl(Path.Combine(root, "pixel-wizard"), new FakeKeyboard(SnippingSetting.SystemDefault)));
        Show(wizard);
        UI.ApplyPalette(PixelColor.Abyss);
        CaptureFrame(root, wizard,"pixel-wizard");
        var body = (C.StackPanel)((C.DockPanel)wizard.Content).Children.OfType<C.ScrollViewer>().Single().Content;
        body.Children.OfType<C.Expander>().Single().IsExpanded = true;
        CaptureFrame(root, wizard, "pixel-diagnostics");
        editor.Select(Tool.Text);
        CaptureFrame(root, editor, "pixel-editor-abyss");
        Check(editor.Background == UI.Skin.Paper && wizard.Background == UI.Skin.Paper && !editor.NeedsProtection, "palette propagates across open windows without image changes");
        var result = UI.OcrResult("PixelGrab  12345\n海鹽蘇打與抹茶布丁");
        Show(result);
        CaptureFrame(root, result, "pixel-ocr");
        UI.ApplyPalette(PixelColor.Berry);
        CaptureFrame(root, result, "pixel-ocr-berry");
        result.Close();
        var monitor = new MonitorBar(new Rectangle(-15000,-15000,100,100), "停止儲存") { Message = "●  GIF   00:01:28" };
        Capture(monitor,root,"monitor"); monitor.Finish(false);
        wizard.Close(); editor.Discard();
        UI.ApplyPalette(PixelColor.Matcha);
    }
}
