using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace PixelGrab;

internal sealed class PrintScreenWizard : Window
{
    readonly PrintScreenControl control;
    readonly TextBlock state = UI.Text("", 15, UI.Accent, true);
    readonly TextBlock original = UI.Text("", 13);
    readonly TextBlock receiver = UI.Text("", 13, UI.Muted);
    readonly TextBlock signal = UI.Text("", 13, UI.Accent, true);
    readonly TextBlock detail = UI.Text("", 13, UI.Muted);
    readonly ComboBox mode;
    readonly Button test;
    readonly CheckBox enabled = new() { Content = L.T("使用 PixelGrab 截圖"), FontSize = 16, Margin = new Thickness(0,0,0,6) };
    readonly Expander diagnostics = new();
    internal void Troubleshoot() { diagnostics.IsExpanded = true; Height = Math.Min(580,SystemParameters.WorkArea.Height); }
    readonly DispatcherTimer testTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    long testUntil;
    bool waiting, closed;
    Settings? hiddenSettings;

    public PrintScreenWizard(PrintScreenControl control)
    {
        this.control = control;
        UI.Surface(this, L.T("PixelGrab    /    Print Screen 設定"), 490, 399);
        MinWidth = 410;
        MinHeight = 380;
        var root = new DockPanel { Margin = new Thickness(21, 16, 21, 16) };
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        UI.Dock(root, actions, Dock.Bottom);
        var body = new StackPanel();
        root.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = root;
        var header = new DockPanel();
        var badge = new Border
        {
            Child = UI.Text("PrtSc", 15, "OnPrimary", true),
            CornerRadius = new CornerRadius(3), BorderThickness = new Thickness(2,2,2,4),
            Padding = new Thickness(12, 6, 12, 6)
        };
        badge.SetResourceReference(Border.BackgroundProperty, "Primary");
        badge.SetResourceReference(Border.BorderBrushProperty, "Line");
        UI.Dock(header, badge, Dock.Right);
        header.Children.Add(UI.Text("Print Screen", 22, UI.Ink, true));
        body.Children.Add(header);
        body.Children.Add(UI.Text(L.T("變更立即生效，不影響 Win + Shift + S。"), 13, UI.Muted).Space(0, 4, 0, 14));
        var panel = new StackPanel();
        panel.Children.Add(enabled);
        enabled.Click += (_,_) => { if (enabled.IsChecked == true) Take(); else Release(); };
        panel.Children.Add(state);
        var technical = new StackPanel();
        technical.Children.Add(original.Space(0, 5, 0, 0));
        technical.Children.Add(receiver.Space(0, 4, 0, 0));
        technical.Children.Add(signal.Space(0, 4, 0, 0));
        var statusBox = new Border
        {
            CornerRadius = new CornerRadius(3), Child = panel,
            BorderThickness = new Thickness(2), Padding = new Thickness(14, 11, 14, 11)
        };
        statusBox.SetResourceReference(Border.BackgroundProperty, "Face");
        statusBox.SetResourceReference(Border.BorderBrushProperty, "Line");
        body.Children.Add(statusBox);
        var row = new DockPanel().Space(0, 14, 0, 12);
        UI.Dock(row, UI.Text(L.T("單按 Print Screen 時"), 14, UI.Ink, true).Space(0, 0, 18, 0), Dock.Left);
        mode = new ComboBox
        {
            ItemsSource = Preferences.Modes.Where(m => m <= Mode.Scroll).Select(Preferences.Label),
            SelectedIndex = (int)control.Capture
        };
        mode.SelectionChanged += (_,_) =>
        {
            if (!control.Ready || mode.SelectedIndex < 0) return;
            try { control.SetCapture((Mode)mode.SelectedIndex); }
            catch (Exception ex) { mode.SelectedIndex = (int)control.Capture; ShowError(ex); }
        };
        row.Children.Add(mode);
        body.Children.Add(row);
        body.Children.Add(UI.Text(L.T("只在 PixelGrab 執行期間生效。關閉上方選項或結束程式，就會恢復原本的功能。"), 13, UI.Muted));
        technical.Children.Add(detail.Space(0, 6, 0, 6));
        test = UI.Btn(L.T("測試快捷鍵"), RunTest, true, L.T("視窗會暫時隱藏，請在其他程式按 Print Screen。"));
        var fixes = new WrapPanel();
        fixes.Children.Add(test);
        fixes.Children.Add(UI.Btn(L.T("重新啟用"), () =>
        {
            if (control.Busy || control.Testing) return;
            if (control.HasClaim) Release();
            if (!control.HasClaim) Take();
        }));
        technical.Children.Add(fixes);
        var link = UI.Btn(L.T("開啟 Windows 鍵盤設定"), () => UI.ShowFile("ms-settings:easeofaccess-keyboard"));
        link.HorizontalAlignment = HorizontalAlignment.Left;
        link.Padding = new Thickness(7, 4, 7, 4);
        link.FontSize = 12;
        technical.Children.Add(link);
        diagnostics.Header = UI.Text(L.T("截圖鍵沒反應？  疑難排解"), 14, UI.Ink, true);
        diagnostics.Content = technical;
        diagnostics.Margin = new Thickness(0,8,0,8);
        diagnostics.Expanded += (_,_) => Height = Math.Min(580,SystemParameters.WorkArea.Height);
        body.Children.Add(diagnostics);
        actions.Children.Add(UI.Btn(L.T("完成"), Close, true));

        testTimer.Tick += (_, _) => UpdateCountdown();
        control.Changed += Refresh;
        Activated += (_, _) => Refresh();
        Closed += (_, _) =>
        {
            closed = true;
            if (IsLoaded && hiddenSettings is { IsVisible:false } previous && !Dispatcher.HasShutdownStarted
                && Application.Current.Windows.OfType<Settings>().Contains(previous)) previous.Show();
            control.Changed -= Refresh;
            testTimer.Stop();
            if (control.Testing) control.Test(false);
        };
        Refresh();
    }

    void RunTest()
    {
        if (control.Testing) { control.Test(false); return; }
        control.Test(true);
        if (!control.Testing) return;
        waiting = true;
        hiddenSettings = Application.Current.Windows.OfType<Settings>().FirstOrDefault(w => w.IsVisible && w.WindowState == WindowState.Normal);
        hiddenSettings?.Hide();
        Hide();
    }

    void ReturnToWizard()
    {
        waiting = false;
        Dispatcher.BeginInvoke(() =>
        {
            if (closed || Application.Current.Dispatcher.HasShutdownStarted) return;
            if (hiddenSettings is { IsVisible:false } window && Application.Current.Windows.OfType<Settings>().Contains(window))
            {
                window.ShowActivated = false; window.Show();
            }
            hiddenSettings = null;
            if (!IsVisible) { ShowActivated = false; Show(); }
        });
    }

    async void Take()
    {
        try { await control.TakeAsync((Mode)mode.SelectedIndex); }
        catch (Exception ex) { Refresh(); ShowError(ex); }
    }

    void Release()
    {
        try { control.Return(); }
        catch (Exception ex) { ShowError(ex); }
    }

    void ShowError(Exception ex)
    {
        Troubleshoot();
        detail.SetResourceReference(TextBlock.ForegroundProperty, "Danger");
        detail.Text = ex.Message;
    }

    void UpdateCountdown()
    {
        long remaining = testUntil - Compat.Milliseconds;
        if (remaining <= 0) control.Test(false, timedOut: true);
        else state.Text = L.F("等候背景按鍵  ·  剩餘 {0} 秒", (remaining + 999) / 1000);
    }

    void Refresh()
    {
        if (control.Testing && !testTimer.IsEnabled)
        {
            testUntil = Compat.Milliseconds + 30000;
            testTimer.Start();
        }
        if (!control.Testing) testTimer.Stop();
        if (waiting && !control.Testing) ReturnToWizard();
        mode.IsEnabled = (!control.HasClaim || control.Ready) && !control.Busy && !control.Testing;
        enabled.IsChecked = control.HasClaim;
        enabled.IsEnabled = !control.Busy && !control.Testing;
        test.Visibility = control.Ready ? Visibility.Visible : Visibility.Collapsed;
        test.Content = control.Testing ? L.T("停止測試") : L.T("測試快捷鍵");
        receiver.Visibility = signal.Visibility = control.Ready ? Visibility.Visible : Visibility.Collapsed;
        receiver.Text = control.ListenerStatus;
        signal.Text = control.LastSignal == "" ? L.T("尚未收到按鍵") : L.T("最近訊號　") + control.LastSignal;
        state.Text = control.Busy ? L.T("正在處理…")
            : control.Ready ? (control.Verified ? L.T("運作正常") : L.T("等待第一次在其他程式使用"))
            : control.HasClaim ? L.T("還原尚未完成") : L.T("維持原本的截圖功能");
        if (control.Testing) UpdateCountdown();
        state.SetResourceReference(TextBlock.ForegroundProperty, control.Ready ? UI.Accent : UI.Ink);
        detail.SetResourceReference(TextBlock.ForegroundProperty, control.Testing || control.Verified ? UI.Accent : UI.Muted);
        detail.Text = control.Message == "" ? L.T("開啟後將使用上方選擇的擷取方式。") : control.Message;
        if (control.Ready && !control.Testing && !control.Verified)
            detail.Text += L.T(" 測試會暫時隱藏視窗，請在其他程式中於 30 秒內單按 Print Screen。");
        try
        {
            var current = control.ReadSetting();
            original.Text = L.T("Windows 剪取設定　") + (current switch
            {
                SnippingSetting.SystemDefault => L.T("系統預設"),
                SnippingSetting.Enabled => L.T("開啟"),
                _ => L.T("關閉")
            });
        }
        catch (Exception ex) { original.Text = L.T("無法讀取鍵盤設定"); ShowError(ex); }
    }
}
