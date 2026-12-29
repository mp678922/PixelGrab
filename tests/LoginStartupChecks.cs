using System;
using System.IO;
using System.Linq;
using PixelGrab;
using W = System.Windows;
using C = System.Windows.Controls;

internal static partial class Checks
{
    static LoginStartup TestStartup(string root, string version = "新版") =>
        new(Path.Combine(root, "測試啟動資料夾"), Path.Combine(root, version + " PixelGrab", "PixelGrab.exe"));

    static void CheckLoginStartup(string root)
    {
        var folder = Path.Combine(root, "測試啟動資料夾");
        var file = Path.Combine(folder, "PixelGrab.lnk");
        foreach (var version in new[] { "舊版", "新版" })
        {
            var path = Directory.CreateDirectory(Path.Combine(root, version + " PixelGrab"));
            File.WriteAllText(Path.Combine(path.FullName, "PixelGrab.exe"), "shortcut target for tests only");
        }
        static void Click(C.Primitives.ButtonBase button) =>
            button.RaiseEvent(new W.RoutedEventArgs(C.Primitives.ButtonBase.ClickEvent));
        void SettingsChoice(bool save, bool enabled)
        {
            var login = TestStartup(root);
            var dialog = new Settings(new Preferences { Folder = root }, _ => { login.Save(() => { }); return ""; }, () => { }, login);
            var dock = (C.DockPanel)dialog.Content;
            var tabs = dock.Children.OfType<C.TabControl>().Single();
            tabs.SelectedIndex = 0;
            var page = (C.StackPanel)((C.ScrollViewer)((C.TabItem)tabs.SelectedItem).Content).Content;
            var toggle = page.Children.OfType<C.CheckBox>().Single(x => (string)x.Content == "登入 Windows 後自動啟動 PixelGrab");
            Check(toggle.IsEnabled && toggle.IsChecked == !enabled, "startup switch reflects actual shortcut");
            toggle.IsChecked = enabled;
            Click(toggle);
            Check(File.Exists(file) != enabled, "startup changes staged until Apply");
            if (save && enabled) Capture(dialog, root, "startup-settings");
            var footer = dock.Children.OfType<C.DockPanel>().Single();
            Click(footer.Children.OfType<C.Button>().Single(b => (string)b.Content == (save ? "套用設定" : "取消")));
        }

        Check(!TestStartup(root).Enabled && !Directory.Exists(folder), "startup defaults off with no writes");
        SettingsChoice(false, true);
        Check(!File.Exists(file), "cancelling leaves startup off");
        SettingsChoice(true, true);
        var installed = TestStartup(root);
        Check(installed is { Enabled:true, OtherVersion:false, Error:null } &&
              installed.Target == Path.Combine(root, "新版 PixelGrab", "PixelGrab.exe"),
              "real Windows shortcut round-trip with Chinese, spaces and --startup");
        var before = File.ReadAllBytes(file);
        installed.Save(() => { });
        Check(before.SequenceEqual(File.ReadAllBytes(file)), "unrelated settings leave startup untouched");
        installed.Enabled = false;
        bool failed = false;
        try { installed.Save(() => throw new IOException("simulate write failure")); }
        catch (IOException) { failed = true; }
        Check(failed && TestStartup(root).Enabled, "failed settings save restores startup");
        SettingsChoice(true, false);
        Check(!File.Exists(file), "opt out removes only the app shortcut");
        var old = TestStartup(root, "舊版");
        old.Enabled = true; old.Save(() => { });
        var moved = TestStartup(root);
        Check(moved.OtherVersion, "moved installation detected");
        moved.Enabled = true; moved.Save(() => {});
        Check(TestStartup(root) is { Enabled:true, OtherVersion:false } && Directory.GetFiles(folder).Length == 1,
              "switch version updates a single shortcut");
        var stale = TestStartup(root);
        stale.Enabled = false;
        File.WriteAllText(file, "foreign");
        bool blocked = false;
        try { stale.Save(() => {}); } catch (IOException) { blocked = true; }
        Check(blocked && TestStartup(root).Error != null && File.ReadAllText(file) == "foreign",
            "foreign shortcut and concurrent changes protected");
        File.Delete(file);
    }

    static void CheckLoginWindow(string root)
    {
        var isolated = new Storage(Path.Combine(root, "login-window"));
        isolated.Write(new Preferences { Keys = [] });
        using var app = new Controller(isolated);
        app.Start(atLogin:true);
        Check(!app.HasShelf, "login starts in tray without displaying history");
        app.Shelf.Reveal();
        Check(app.Shelf.IsVisible && !app.Shelf.ShowActivated, "history can be opened after login");
        app.Shelf.Exiting = true;
        app.Shelf.Close();
    }
}
