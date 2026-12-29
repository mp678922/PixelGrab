using System.Windows;
using System.Windows.Controls;

namespace PixelGrab;

internal sealed class Welcome : Window
{
    internal readonly CheckBox Print = Option(L.T("用 Print Screen 框選截圖"));
    internal readonly CheckBox Login = Option(L.T("登入 Windows 後在背景待命"));
    internal readonly CheckBox Copy = Option(L.T("自動複製到剪貼簿"));
    internal readonly CheckBox Keep = Option(L.T("在本機保留最近 10 張截圖"));
    internal readonly CheckBox Sound = Option(L.T("播放快門聲"));
    internal readonly CheckBox FocusShelf = Option(L.T("截圖後開啟歷史小窗並取得焦點"), false);
    static CheckBox Option(string label, bool on = true) => new()
    {
        Content = label, IsChecked = on, Margin = new Thickness(5,5,0,5), FontSize = 15
    };

    internal Welcome(Preferences prefs, LoginStartup startup, Action<Preferences> save)
    {
        UI.Surface(this, L.T("PixelGrab    /    第一次使用"), 484, 500);
        MinWidth = 398; MinHeight = 360;
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        var root = new DockPanel { Margin = new Thickness(24,16,24,18) };
        Content = root;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        UI.Dock(root, buttons, Dock.Bottom);
        var error = UI.Text("",13,"Danger");
        UI.Dock(root, error, Dock.Bottom);
        var body = new StackPanel();
        root.Children.Add(new ScrollViewer { Content=body, VerticalScrollBarVisibility=ScrollBarVisibility.Auto });
        var header = new StackPanel { Orientation = Orientation.Horizontal };
        header.Children.Add(UI.Skin.Logo(38));
        header.Children.Add(UI.Text(L.T("歡迎使用 PixelGrab"),22,UI.Ink,true).Space(12,0,0,0));
        body.Children.Add(header);
        body.Children.Add(UI.Text(L.T("選好習慣，之後也能從設定修改。"),14,UI.Muted).Space(0,5,0,10));
        body.Children.Add(UI.Text(L.T("推薦設定"),14,UI.Accent,true));
        body.Children.Add(Print); body.Children.Add(Login);
        if (startup.Error != null) { Login.IsEnabled = false; Login.IsChecked = false; error.Text = startup.Error; }
        body.Children.Add(UI.Text(L.T("截圖完成後"),14,UI.Accent,true).Space(0,9,0,0));
        body.Children.Add(Copy); body.Children.Add(Keep); body.Children.Add(Sound); body.Children.Add(FocusShelf);
        Keep.Click += (_,_) => { FocusShelf.IsEnabled = Keep.IsChecked == true; if (!FocusShelf.IsEnabled) FocusShelf.IsChecked = false; };
        body.Children.Add(UI.Text(prefs.Keys.Count==0?L.T("測試時按小窗「截圖」。關閉後會清除測試資料及預設測試輸出。"):L.T("預設只顯示短暫通知。先試用可按 Ctrl + Shift + A 截圖，不變更登入啟動或 Print Screen。"),13,UI.Muted).Space(0,9,0,8));
        buttons.Children.Add(UI.Btn(L.T("先試用看看"), Close));
        buttons.Children.Add(UI.Btn(L.T("套用所選設定"), () =>
        {
            if (Copy.IsChecked != true && Keep.IsChecked != true) { error.Text = L.T("請至少選擇複製或保留圖片，避免截圖遺失。"); return; }
            var next = prefs.Clone();next.OtherDisplay=-1;
            foreach (var m in Preferences.Modes.Where(m => m <= Mode.Scroll))
                next.Actions[m] = new Flow { Copy=Copy.IsChecked == true, Remember=Keep.IsChecked == true,
                    Display=Keep.IsChecked == true && FocusShelf.IsChecked == true?2:0,
                    CaptureSound=Sound.IsChecked == true };
            if (Login.IsEnabled) startup.Enabled = Login.IsChecked == true;
            try { startup.Save(() => save(next)); }
            catch (Exception ex) { error.Text = ex.Message; return; }
            DialogResult = true;
        }, true));
    }
}
