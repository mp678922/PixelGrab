using System.Windows;
using System.Windows.Controls;
using System.Runtime.InteropServices;

namespace PixelGrab;

internal sealed partial class Editor
{
    internal string? VersionSource {get;set;}
    [DllImport("user32")] static extern uint GetClipboardSequenceNumber();
    readonly HashSet<object> saved = [];
    readonly HashSet<object> retained = [];
    object? copied;
    uint sequence;
    readonly bool protectOriginal;
    bool retryCopy, leaving;
    readonly TextBlock warning = UI.Text("", 13, "OnCapture", true);
    readonly DockPanel changes = new();
    Button retry = null!;
    Button? keepVersion;
    internal bool NeedsProtection => !saved.Contains(doc.Revision) && !ClipboardCurrent && (doc.HasEdits || protectOriginal);
    bool ClipboardCurrent => copied == doc.Revision && sequence == GetClipboardSequenceNumber();

    void CreateProtection(DockPanel root)
    {
        changes.SetResourceReference(Panel.BackgroundProperty, "Capture");
        if (store != null && complete == null)
            UI.Dock(changes, keepVersion = UI.Btn(L.T("保留新版本"), KeepVersion, tip: L.T("加入最近十張，保留原圖，超過十張會移除最舊暫存")), Dock.Right);
        retry = UI.Btn(L.T("重新複製"), Copy, true);
        UI.Dock(changes, retry, Dock.Right);
        changes.Children.Add(warning.Space(14, 4, 4, 4));
        UI.Dock(root, changes, Dock.Bottom);
        Activated += (_, _) => UpdateProtection();
        Closing += (_, e) =>
        {
            if (leaving) return;
            e.Cancel = true;
            try
            {
                FinishText();
                if (!NeedsProtection) { e.Cancel = false; return; }
                if (prefs.AutoCopyEdits && complete == null && doc.HasEdits)
                {
                    e.Cancel = !TryCopy(); return;
                }
                var dialog = new Window { Owner = this, ResizeMode = ResizeMode.NoResize, SizeToContent = SizeToContent.Height };
                UI.Surface(dialog, L.T("PixelGrab    /    保留修改"), 430, 190);
                dialog.Height = double.NaN;
                dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
                var layout = new StackPanel { Margin = new Thickness(18) };
                var title=new DockPanel();
                UI.Dock(title,UI.Skin.Logo(32).Space(0,0,9,0),Dock.Left);
                title.Children.Add(UI.Text(L.T("這張圖片尚未保留"),18,UI.Ink,true));layout.Children.Add(title);
                layout.Children.Add(UI.Text(L.T("直接捨棄會失去這次的內容。"), 14, UI.Muted).Space(0, 6, 0, 16));
                var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
                bool keep = false, discard = false;
                buttons.Children.Add(UI.Btn(L.T("捨棄"), () => { discard = true; dialog.Close(); }));
                var stay = UI.Btn(L.T("繼續編輯"), dialog.Close);
                stay.IsCancel = true; stay.IsDefault = true; buttons.Children.Add(stay);
                buttons.Children.Add(UI.Btn(complete == null ? L.T("複製並關閉") : L.T("完成並關閉"), () => { keep = true; dialog.Close(); }, true));
                layout.Children.Add(buttons);
                dialog.Content = layout; dialog.ShowDialog();
                e.Cancel = !(discard || (keep && (complete != null ? complete(bitmap) : TryCopy())));
            }
            catch (Exception ex) { UI.Error(ex.Message); }
        };
    }

    internal void Discard() { leaving = true; Close(); }
    internal void KeepVersion()
    {
        FinishText();
        if (store == null || complete != null || retained.Contains(doc.Revision)) return;
        VersionSource=store.AddVersion(bitmap,VersionSource); retained.Add(doc.Revision);
        saved.Add(doc.Revision);
        UpdateProtection();
        status.Text = L.T("已保留新版本");
    }
    internal bool TryCopy(Action<D.Bitmap>? copy = null)
    {
        try
        {
            (copy ?? Desktop.Copy)(bitmap);
            copied = doc.Revision; sequence = GetClipboardSequenceNumber(); retryCopy = false;
            UpdateProtection(); status.Text = L.T("已複製最新圖片");
            return true;
        }
        catch (Exception e)
        {
            retryCopy = true; UpdateProtection();
            warning.ToolTip = e.Message;
            return false;
        }
    }
    void UpdateProtection()
    {
        bool stale = !ClipboardCurrent && (doc.HasEdits || copied != null || protectOriginal);
        changes.Visibility = When(retryCopy || stale);
        retry.Visibility = When(retryCopy);
        if (keepVersion != null) keepVersion.IsEnabled = !retained.Contains(doc.Revision);
        warning.Text = retryCopy ? L.T("複製失敗，圖片仍在這裡。請重新複製。")
            : complete != null ? L.T("尚未輸出，按「完成標註」後才會套用截圖流程。")
            : protectOriginal && !doc.HasEdits && !saved.Contains(doc.Revision) ? L.T("這張圖片尚未保留。請複製或另存。")
            : saved.Contains(doc.Revision) ? L.T("已保留圖片。貼上前請重新複製。")
            : L.T("圖片已修改。貼上前請複製最新圖片。");
    }
    internal void Commit()
    {
        FinishText();
        if (complete?.Invoke(bitmap) == true) Discard();
        else { warning.Text = L.T("部分輸出失敗，圖片仍在這裡。請檢查後再按完成。"); changes.Visibility = Visibility.Visible; }
    }
    void Copy() { FinishText(); TryCopy(); }
    void Save()
    {
        FinishText();
        if (UI.Save(bitmap, prefs) is not string output) return;
        saved.Add(doc.Revision); UpdateProtection(); status.Text = L.T("已另存圖片"); UI.OpenLink(status,output);
    }
}
