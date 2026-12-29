using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;

namespace PixelGrab;

internal sealed partial class Settings : Window
{
    readonly Preferences value;
    internal bool RecordingEdited {get;private set;}
    readonly Dictionary<Mode, TextBox> hotkeys = [];
    readonly TextBlock problem = UI.Text("", 12, "Danger");
    readonly TextBlock sample = UI.Text("", 13, UI.Accent);
    readonly TextBox path = new(), pattern = new();
    readonly Func<Preferences, string> apply;
    public Settings(Preferences source, Func<Preferences, string> apply, Action openWizard, LoginStartup startup, Action? checkUpdate=null)
    {
        this.apply = apply; value = source.Clone();
        UI.Surface(this, L.T("PixelGrab    /    設定"), 674, 626); MinWidth = 490; MinHeight = 430;
        var root = new DockPanel { Margin = new Thickness(20, 15, 20, 17) };
        var foot = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
        UI.Dock(foot, UI.Btn(L.T("套用設定"), Save, true), Dock.Right);
        UI.Dock(foot, UI.Btn(L.T("取消"), Close), Dock.Right); foot.Children.Add(problem);
        UI.Dock(root, foot, Dock.Bottom);
        tabs = new TabControl();
        StackPanel Page(string name)
        {
            var page = new StackPanel { Margin = new Thickness(19, 10, 20, 16) };
            tabs.Items.Add(new TabItem { Header = name, Padding = new Thickness(12, 8, 12, 8), Content = new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } });
            return page;
        }
        void Details(StackPanel parent,string label,UIElement content)
        {
            parent.Children.Add(new Expander { Header=UI.Text(label,14,UI.Accent,true),Content=content,Margin=new Thickness(0,8,0,5) });
        }
        var keys = Page(L.T("一般"));
        string[] codes = ["auto", "en", "zh-TW", "ja"];
        string[] languages = [L.T("跟隨 Windows"), "English", L.T("繁體中文"), L.T("日本語")];
        Row(keys, L.T("語言 / Language"), Picker(languages, languages[Math.Max(0,Array.IndexOf(codes,value.Language))],
            selected => value.Language = codes[Array.IndexOf(languages,selected)]));
        BuildStartup(keys,startup);
        var sounds=new WrapPanel();
        keys.Children.Add(sounds);
        var master=new CheckBox { Content=L.T("截圖音效"),VerticalAlignment=VerticalAlignment.Center,ToolTip=L.T("套用到所有截圖方式。可在「擷取」分別設定。") };
        sounds.Children.Add(master);
        sounds.Children.Add(UI.Btn(L.T("試聽"),Shutter.Play).Space(8,0,0,0));
        var modes=Preferences.Modes.Where(m=>m<=Mode.Scroll).ToArray();
        void SyncSound()
        {
            bool on=value.For(Mode.Region).CaptureSound;
            master.IsChecked=modes.All(m=>value.For(m).CaptureSound==on)?on:null;
            master.Content=master.IsChecked==null?L.T("截圖音效（部分開啟）"):L.T("截圖音效");
        }
        var keyHeader = new DockPanel().Space(0, 4, 0, 8);
        UI.Dock(keyHeader, UI.Btn(L.T("Print Screen 設定"), openWizard, true), Dock.Right);
        keyHeader.Children.Add(UI.Text(L.T("全域快捷鍵"), 16, UI.Ink, true));
        keys.Children.Add(keyHeader);
        keys.Children.Add(UI.Text(L.T("點欄位後按組合鍵，Backspace 清除。再按錄製鍵即可停止。"), 12, UI.Muted).Space(0, 0, 0, 10));
        var extraKeys = new StackPanel();

        foreach (var mode in Preferences.Modes)
        {
            var field = new TextBox { Text = value.Keys.GetValueOrDefault(mode, ""), IsReadOnly = true, ToolTip = L.T("輸入 Ctrl、Shift 或 Alt 加按鍵") };
            field.PreviewKeyDown += (_, e) =>
            {
                if(mode is Mode.Gif or Mode.RepeatGif) value.GifDefaults=false;
                var key = e.Key == Key.System ? e.SystemKey : e.Key;
                if (key == Key.Tab) return;
                e.Handled = true;
                if (key is Key.Delete or Key.Back) { field.Clear(); return; }
                if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt) return;
                var mods = Keyboard.Modifiers;
                if (key == Key.PrintScreen && mods == ModifierKeys.None) { problem.Text = L.T("請點右上角的「Print Screen 設定」。"); return; }
                if (mods == ModifierKeys.None || mods.HasFlag(ModifierKeys.Windows) || key == Key.F12) { problem.Text = L.T("請使用 Ctrl、Shift 或 Alt 組合鍵，保留 F12。"); return; }
                var code = (F.Keys)KeyInterop.VirtualKeyFromKey(key);
                if (mods.HasFlag(ModifierKeys.Alt)) code |= F.Keys.Alt;
                if (mods.HasFlag(ModifierKeys.Shift)) code |= F.Keys.Shift;
                if (mods.HasFlag(ModifierKeys.Control)) code |= F.Keys.Control;
                field.Text = new F.KeysConverter().ConvertToInvariantString(code) ?? ""; problem.Text = "";
            };
            hotkeys[mode] = field; Row(mode is Mode.Region or Mode.History or Mode.Gif ? keys : extraKeys, Preferences.Label(mode), field);
        }
        Details(keys,L.T("更多快捷鍵"),extraKeys);
        var about=new WrapPanel();
        string resources=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Resources");
        about.Children.Add(UI.Btn(L.T("使用說明"),()=>{
            string file=Path.Combine(resources,"Documentation","README.md");
            if(!File.Exists(file))throw new IOException(L.T("找不到使用說明，請完整解壓縮 PixelGrab。"));
            System.Diagnostics.Process.Start(Path.Combine(Environment.SystemDirectory,"notepad.exe"),"\""+file+"\"")?.Dispose();
        }));
        about.Children.Add(UI.Btn(L.T("授權文件"),()=>UI.OpenLocation(Path.Combine(resources,"Licenses","NOTICE.txt"))).Space(8,0,0,0));
        var aboutPage=new StackPanel();
        var credit=new WrapPanel { VerticalAlignment=VerticalAlignment.Center };
        credit.Children.Add(UI.Text("Hikari Yun",16,UI.Ink,true).Space(0,0,14,0));
        credit.Children.Add(UI.Btn("GitHub · mp678922/PixelGrab",()=>UI.ShowFile(Updates.Repository),tip:Updates.Repository));
        aboutPage.Children.Add(credit);
        string[] modesUpdate=[L.T("自動檢查，有新版時提醒"),L.T("閒置時自動更新"),L.T("只手動檢查")];
        Row(aboutPage,L.T("軟體更新"),Picker(modesUpdate,modesUpdate[Compat.Clamp(value.UpdateMode,0,2)],s=>value.UpdateMode=Array.IndexOf(modesUpdate,s)));
        if(checkUpdate!=null)about.Children.Insert(0,UI.Btn(L.T("檢查更新"),checkUpdate,true).Space(0,0,8,0));
        about.Children.Add(UI.Btn(L.T("更新日誌"),()=>UI.ShowFile(Updates.Releases)).Space(8,0,0,0));
        aboutPage.Children.Add(about);
        Details(keys,L.T("關於 PixelGrab ")+Updates.Current,aboutPage);
        extraKeys.Children.Add(UI.Btn(L.T("恢復預設快捷鍵"), () =>
        {
            var defaults = new Preferences(); value.GifDefaults=true;
            foreach (var pair in hotkeys) pair.Value.Text = defaults.Keys.GetValueOrDefault(pair.Key, "");
            problem.Text = "";
        }));
        var actions = Page(L.T("擷取"));
        TitleRow(actions, L.T("截圖後"));
        var type = new ComboBox { ItemsSource = modes.Select(Preferences.Label), SelectedIndex = 0 };
        Row(actions, L.T("擷取方式"), type);
        var choices = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Columns = 5, Margin = new Thickness(0,12,0,0) };
        var presets = new[] { L.T("直接貼圖"), L.T("先編輯"), L.T("自動存檔"), L.T("遮蔽資料"), L.T("自訂") };
        int scenario = 0;
        actions.Children.Add(choices);
        var summary = UI.Text("",14,UI.Accent,true);
        var summaryBox = new Border { Child = summary, Padding = new Thickness(12, 10, 12, 10),
            CornerRadius = new CornerRadius(2), Margin = new Thickness(2,8,2,5), BorderThickness = new Thickness(4,0,0,0) };
        summaryBox.SetResourceReference(Border.BackgroundProperty, "Paper");
        summaryBox.SetResourceReference(Border.BorderBrushProperty, "Header");
        actions.Children.Add(summaryBox);
        var soundRow = new WrapPanel();
        actions.Children.Add(soundRow);
        string[] feedback=[L.T("浮動通知"),L.T("顯示歷史小窗"),L.T("歷史小窗並取得焦點"),L.T("不顯示")];
        var displayMode=new ComboBox {ItemsSource=feedback};
        Row(actions,L.T("完成後顯示"),displayMode);
        var shake=Check(L.T("小窗取得焦點時輕震一下"),true,on=>value.For(modes[type.SelectedIndex]).ShakeOnFocus=on);
        actions.Children.Add(shake);
        var notices=new StackPanel { Margin=new Thickness(12,3,0,4)};
        var others=new[]{L.T("跟隨矩形截圖")}.Concat(feedback).ToArray();
        Row(notices,L.T("GIF、取色、文字"),Picker(others,others[value.OtherDisplay+1],s=>value.OtherDisplay=Array.IndexOf(others,s)-1));
        Row(notices,L.T("通知秒數"),Slider(2,10,value.Seconds,v=>value.Seconds=v));
        string[] corners=[L.T("自動（避開選區）"),L.T("右下"),L.T("左下"),L.T("右上"),L.T("左上")];
        Row(notices,L.T("通知位置"),Picker(corners,corners[value.Corner],s=>value.Corner=Array.IndexOf(corners,s)));
        notices.Children.Add(Check(L.T("隱私模式（隱藏通知預覽、文字和檔名）"),value.PrivateTips,v=>value.PrivateTips=v));
        notices.Children.Add(Check(L.T("滑鼠移入通知時暫停倒數（按鈕一律暫停）"),value.PauseTips,v=>value.PauseTips=v));
        notices.Children.Add(Check(L.T("合併連續截圖通知"),value.GroupTips,v=>value.GroupTips=v));
        notices.Children.Add(Check(L.T("擷取時隱藏桌面釘圖"),value.HidePins,v=>value.HidePins=v));
        Details(actions,L.T("更多通知與隱私設定"),notices);
        void UpdateDisplay(Flow f)
        {
            displayMode.IsEnabled=!f.Edit;
            displayMode.ToolTip=f.Edit?L.T("自動開啟編輯器時不重複顯示通知"):null;
            shake.Visibility=!f.Edit && f.Display==2?Visibility.Visible:Visibility.Collapsed;
            shake.IsChecked=f.ShakeOnFocus;
        }
        displayMode.SelectionChanged+=(_,_)=>{
            if(displayMode.SelectedIndex<0 || type.SelectedIndex<0)return;
            var f=value.For(modes[type.SelectedIndex]);
            f.Display=displayMode.SelectedIndex;UpdateDisplay(f);
        };
        var group = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
        actions.Children.Add(group);
        void CheckFlow(bool switchingMode)
        {
            group.Children.Clear();
            var selectedMode = modes[type.SelectedIndex];
            if (switchingMode) scenario = value.For(selectedMode).PresetIndex();
            else if (scenario < 4) value.Actions[selectedMode] = value.For(selectedMode).WithPreset(scenario);
            for (int i = 0; i < presets.Length; i++) UI.SetPrimary((Button)choices.Children[i], i == scenario);
            var f = value.For(selectedMode);
            summary.Text = scenario switch
            {
                0 => L.T("截完即可貼上，最近 10 張保留在歷史小窗。"),
                1 => L.T("先開啟編輯器。按「完成標註」後才複製並加入最近 10 張。"),
                2 => L.T("複製、加入最近 10 張，並依下方設定自動存檔。"),
                3 => L.T("先開啟實色遮蔽。確認遮好後按「完成標註」，才會複製並加入最近 10 張。"),
                _ => L.T("依照下方選項處理這種截圖。")
            };
            soundRow.Children.Clear();
            SyncSound();
            var sound = Check(L.T("這種截圖播放音效"), f.CaptureSound, v => {f.CaptureSound=v; SyncSound();});
            sound.VerticalAlignment = VerticalAlignment.Center;
            var preview = UI.Btn(L.T("試聽"), Shutter.Play, tip: L.T("播放一次快門聲，不更改設定"));
            preview.Padding = new Thickness(10, 3, 10, 3);
            soundRow.Children.Add(sound);
            soundRow.Children.Add(preview);
            bool advanced = scenario == 4;
            group.Visibility = advanced ? Visibility.Visible : Visibility.Collapsed;
            void Add(string title, bool on, Action<bool> change) => group.Children.Add(Check(title, on, change));
            Add(L.T("複製圖片到剪貼簿"), f.Copy, v => f.Copy = v);
            Add(L.T("保留在本機最近 10 張"), f.Remember, v => f.Remember = v);
            displayMode.SelectedIndex=f.Display;
            UpdateDisplay(f);
            Add(L.T("自動另存一份到輸出資料夾"), f.Save, v => f.Save = v);
            var edit = Check(L.T("開啟編輯器（輸出後，優先取得焦點）"), f.Edit, v => { f.Edit = v; UpdateDisplay(f); });
            var mask = Check(L.T("預選實色遮蔽"), f.StartMask, v => f.StartMask = v);
            mask.Margin = new Thickness(25,3,0,6);
            void ReviewOptions()
            {
                edit.IsEnabled = !f.Review; mask.IsEnabled = f.Review;
                if (f.Review) { edit.IsChecked = false; f.Edit = false; }
                else { mask.IsChecked = false; f.StartMask = false; }
                UpdateDisplay(f);
            }
            group.Children.Add(edit);
            Add(L.T("先編輯，確認後才輸出"), f.Review, v => { f.Review = v; ReviewOptions(); });
            group.Children.Add(mask); ReviewOptions();


        }
        type.SelectionChanged += (_, _) => CheckFlow(true);
        for (int i = 0; i < presets.Length; i++)
        {
            int index = i;
            var choice = UI.Btn(presets[i], () => { scenario = index; CheckFlow(false); });
            choice.Padding = new Thickness(2,8,2,8);
            choices.Children.Add(choice);
        }
        master.Click+=(_,_)=>{
            foreach(var m in modes) value.For(m).CaptureSound=master.IsChecked==true;
            CheckFlow(true);
        };
        CheckFlow(true);
        TitleRow(actions,L.T("儲存位置"));
        path.Text = value.Folder; pattern.Text = value.Pattern;
        var choose = new DockPanel();
        UI.Dock(choose, UI.Btn(L.T("瀏覽"), () => { using var d = new F.FolderBrowserDialog { SelectedPath = path.Text }; if (d.ShowDialog() == F.DialogResult.OK) path.Text = d.SelectedPath; }), Dock.Right);
        UI.Dock(choose,UI.Btn(L.T("開啟"),()=>UI.OpenFolder(path.Text),tip:L.T("開啟欄位中的資料夾，若尚未建立會先建立")),Dock.Right);
        choose.Children.Add(path); Row(actions, L.T("資料夾"), choose);
        var gif=UI.Btn(L.T("GIF 錄製設定"),()=>{});
        gif.HorizontalAlignment=HorizontalAlignment.Left;
        void GifLabel()
        {
            var opt=value.Recording;
            string width=opt.Width==0?L.T("原尺寸"):L.F("最寬 {0} px", opt.Width);
            gif.Content=L.F("GIF 錄製設定    {0} FPS  ·  {1}", opt.Fps, width);
        }
        gif.Click+=(_,_)=>{
            var draft=value.Recording with {};
            var dialog=new RecordingSetup(draft,()=>{},false) { Owner=this };
            if(dialog.ShowDialog()!=true)return;
            RecordingEdited=true;value.Recording=draft;GifLabel();
        };
        GifLabel();
        actions.Children.Add(gif.Space(0,8,0,2));
        var output=new StackPanel();
        Details(actions,L.T("檔名與圖片格式"),output);
        var classification = Picker([L.T("不分類"), L.T("依日期"), L.T("依程式")], L.T(value.Organize), s => { value.Organize = L.Source(s); Preview(); });
        Row(output, L.T("分類"), classification);
        Row(output, L.T("檔名範本"), pattern);
        output.Children.Add(UI.Text(L.T("可用 {yyyyMMdd}、{HHmmss}、{fff}、{index}、{app}、{mode}"), 12, UI.Muted).Space(0, 5, 0, 10));
        var quality = Slider(10,100,value.Quality,v=>value.Quality=v);
        var qualityGroup = new StackPanel();
        Row(qualityGroup, L.T("JPEG 品質"), quality);
        void ShowQuality() => qualityGroup.Visibility = value.Format == "JPG" ? Visibility.Visible : Visibility.Collapsed;
        var format = Picker(["PNG", "JPG", "BMP"], value.Format, v => { value.Format = v; Preview(); ShowQuality(); });
        Row(output, L.T("圖片格式"), format);
        output.Children.Add(qualityGroup); ShowQuality();
        var example=new DockPanel().Space(0,8,0,4);
        UI.Dock(example,UI.Btn(L.T("開啟資料夾"),()=>{
            Preview();
            string dir=Storage.ExportFolder(value,"Chrome",DateTime.Now);
            UI.OpenFolder(Directory.Exists(dir)?dir:value.Folder);
        },tip:L.T("範例子資料夾尚未建立時，開啟輸出資料夾")),Dock.Right);
        example.Children.Add(sample); output.Children.Add(example);
        output.Children.Add(UI.Btn(L.T("恢復預設輸出"), () =>
        {
            var defaults = new Preferences();
            path.Text = defaults.Folder; pattern.Text = defaults.Pattern;
            classification.SelectedItem = L.T(defaults.Organize); format.SelectedItem = defaults.Format;
            quality.Children.OfType<Slider>().Single().Value = defaults.Quality;
        }));
        path.TextChanged += (_, _) => Preview(); pattern.TextChanged += (_, _) => Preview(); Preview();
        var advanced=new StackPanel();
        Details(actions,L.T("進階擷取"),advanced);
        void BuildCapture()
        {
            advanced.Children.Clear();
            advanced.Children.Add(Check(L.T("精準框選（放開後可微調或標註）"),value.Precise,v=>value.Precise=v));
            advanced.Children.Add(Check(L.T("快速框選也顯示放大鏡"),value.Magnifier,v=>value.Magnifier=v));
            advanced.Children.Add(Check(L.T("包含滑鼠游標"),value.Pointer,v=>value.Pointer=v));
            Row(advanced,L.T("延遲秒數"),Slider(0,15,value.Delay,v=>value.Delay=v));
            advanced.Children.Add(Check(L.T("關閉編輯器時自動複製修改結果"),value.AutoCopyEdits,v=>value.AutoCopyEdits=v));
            advanced.Children.Add(Check(L.T("合併連續相同的截圖"),value.MergeCopies,v=>value.MergeCopies=v));
            advanced.Children.Add(Check(L.T("離開後仍保留 OCR 文字和來源預覽（本機）"),value.SaveOcr,v=>value.SaveOcr=v));
            advanced.Children.Add(UI.Btn(L.T("恢復這種截圖的預設流程"),()=>{value.Actions[modes[type.SelectedIndex]]=new Flow{Display=0}; CheckFlow(true);}));
            advanced.Children.Add(UI.Btn(L.T("恢復擷取預設值"),()=>{
                value.Precise=value.Magnifier=value.AutoCopyEdits=value.Pointer=false;
                value.MergeCopies=true;value.Delay=0; BuildCapture();
            },tip:L.T("保留文字保存偏好和各種截圖流程")));
        }
        BuildCapture();
        var appearance = Page(L.T("外觀"));
        appearanceTab = (TabItem)tabs.Items[tabs.Items.Count-1];
        tabs.SelectionChanged += (_,e) =>
        {
            if(e.OriginalSource!=tabs || !appearanceTab.IsSelected || appearance.Children.Count!=0) return;
            BuildAppearance(appearance);
            var display=new StackPanel();
            appearance.Children.Add(display);
            void BuildDisplay()
            {
                display.Children.Clear();
                display.Children.Add(Check(L.T("小窗自動避開截圖區域（置頂時停用）"),value.Dodge,v=>value.Dodge=v));
                display.Children.Add(Check(L.T("小窗保持最上層"),value.Topmost,v=>value.Topmost=v));
                Row(display,L.T("不透明度"),Slider(40,100,value.Opacity,v=>value.Opacity=v));
                Row(display,L.T("十宮格每列縮圖"),Picker(["5","2"],value.Columns.ToString(),s=>value.Columns=int.Parse(s)));
                display.Children.Add(UI.Btn(L.T("恢復小窗預設值"),()=>{
                    value.Dodge=false;value.Topmost=false;value.Opacity=100;value.Columns=5;BuildDisplay();
                },tip:L.T("保留視窗位置和大小")));
            }
            BuildDisplay();
        };
        root.Children.Add(tabs); Content = root;
    }
    static void BuildStartup(StackPanel page, LoginStartup startup)
    {
        TitleRow(page, L.T("開機自動啟動"));
        var note = UI.Text("", 12, UI.Muted).Space(26, 0, 0, 4);
        var targetRow=new WrapPanel { Margin=new Thickness(26,0,0,0) };
        var update = UI.Btn(L.T("改用目前版本"), () => startup.Enabled = true);
        update.Click += (_, _) => Refresh();
        update.HorizontalAlignment = HorizontalAlignment.Left;
        var enabled = Check(L.T("登入 Windows 後自動啟動 PixelGrab"), startup.Enabled, on =>
        {
            startup.Enabled = on;
            Refresh();
        });
        enabled.IsEnabled = startup.Error == null;
        page.Children.Add(enabled);
        page.Children.Add(note);
        update.Margin=new Thickness(0,4,6,4);
        targetRow.Children.Add(update);
        targetRow.Children.Add(UI.Btn(L.T("開啟檔案位置"),()=>UI.OpenLocation(startup.Target!),tip:L.T("在檔案總管顯示啟動捷徑指向的版本")));
        page.Children.Add(targetRow);
        void Refresh()
        {
            targetRow.Visibility = startup.OtherVersion ? Visibility.Visible : Visibility.Collapsed;
            note.Text = startup.Error ?? (startup.OtherVersion
                ? L.T("啟動捷徑指向其他版本或位置。\n") + startup.Target
                : L.T("僅限目前帳戶。登入後在系統匣待命，不會彈出歷史小窗。"));
        }
        Refresh();
    }
    void Preview()
    {
        value.Pattern = pattern.Text; value.Folder = path.Text;
        try { sample.Text = Path.Combine(Storage.ExportFolder(value, "Chrome", DateTime.Now), Storage.Name(value, "Chrome", Mode.Region, DateTime.Now, 1) + "." + value.Format.ToLowerInvariant()); }
        catch { sample.Text = L.T("請輸入有效路徑"); }
    }
    internal void Save()
    {
        Preview(); value.Keys = hotkeys.ToDictionary(k => k.Key, k => k.Value.Text);
        if (!Compat.FullPath(value.Folder) || string.IsNullOrWhiteSpace(value.Pattern))
        {
            tabs.SelectedIndex=1;
            var field=!Compat.FullPath(value.Folder)?path:pattern;
            for(DependencyObject? node=field;node!=null;node=LogicalTreeHelper.GetParent(node))
                if(node is Expander section)section.IsExpanded=true;
            field.Focus();field.BringIntoView();
            problem.Text = L.T("請填寫輸出資料夾和檔名"); return;
        }
        if (value.Actions.Any(kv => !kv.Value.Copy && !kv.Value.Save && !kv.Value.Remember && !kv.Value.Edit)) { problem.Text = L.T("每個流程需保留至少一種圖片輸出"); return; }
        problem.Text = apply(value);
        if (problem.Text.Length == 0) Close();
    }
    static void TitleRow(Panel p, string s) => p.Children.Add(UI.Text(s, 16, UI.Ink, true).Space(0, 12, 0, 10));
    static void Row(Panel parent, string name, FrameworkElement control)
    {
        var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
        var label = UI.Text(name); label.Width = 139; UI.Dock(row, label, Dock.Left);
        row.Children.Add(control); parent.Children.Add(row);
    }
    static CheckBox Check(string name, bool on, Action<bool> change)
    {
        var c = new CheckBox { Content = name, IsChecked = on }; c.Click += (_, _) => change(c.IsChecked == true); return c;
    }
    static ComboBox Picker(string[] values, string current, Action<string> change)
    {
        var b = new ComboBox { ItemsSource = values, SelectedItem = current }; b.SelectionChanged += (_, _) => change((string)b.SelectedItem); return b;
    }
    static DockPanel Slider(int min, int max, int current, Action<int> set)
    {
        var row = new DockPanel(); var readout = UI.Text(current.ToString(), 13, UI.Accent); readout.Width = 36;
        var slider = new System.Windows.Controls.Slider { Minimum = min, Maximum = max, Value = current, IsSnapToTickEnabled = true, TickFrequency = 1, Margin = new Thickness(0, 6, 12, 6) };
        slider.ValueChanged += (_, _) => { int next = (int)slider.Value; readout.Text = next.ToString(); set(next); };
        UI.Dock(row, readout, Dock.Right); row.Children.Add(slider); return row;
    }
}
