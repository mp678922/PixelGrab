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

    static void CheckLoginStartup(string root,bool desktop)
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
            // Calling Save directly lets a headless runner report exceptions instead of opening UI.Error.
            if (!desktop)
            {
                if (save) dialog.Save(); else dialog.Close();
                return;
            }
            if (save && enabled) Capture(dialog, root, "startup-settings");
            var footer = dock.Children.OfType<C.DockPanel>().Single();
            Click(footer.Children.OfType<C.Button>().Single(b => (string)b.Content == (save ? "套用設定" : "取消")));
        }

        Check(!TestStartup(root).Enabled && !Directory.Exists(folder), "startup defaults off with no writes");
        static bool Unexpected(string from,string to) => throw new InvalidOperationException("Unexpected startup prompt");
        Check(!TestStartup(root).RepairOnLaunch(Unexpected) && !Directory.Exists(folder),"manual launch never opts into startup");
        SettingsChoice(false, true);
        Check(!File.Exists(file), "cancelling leaves startup off");
        SettingsChoice(true, true);
        var installed = TestStartup(root);
        Check(installed is { Enabled:true, OtherVersion:false, Error:null } &&
              installed.Target == Path.Combine(root, "新版 PixelGrab", "PixelGrab.exe"),
              "real Windows shortcut round-trip with Chinese, spaces and --startup");
        var currentPath=installed.Target;
        var before = File.ReadAllBytes(file);
        Check(!installed.RepairOnLaunch(Unexpected),"same path skips startup repair");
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
        var prior=File.ReadAllBytes(file);
        int questions=0;
        Check(!moved.RepairOnLaunch((from,to)=>{
            questions++;
            Check(from==old.Target && to==currentPath,"startup prompt identifies both copies");
            return false;
        }) && questions==1 && prior.SequenceEqual(File.ReadAllBytes(file)),"declining keeps existing startup shortcut untouched");
        Check(moved.RepairOnLaunch((_,_)=>{questions++;return true;}) && questions==2,"adopt current copy only after confirmation");
        Check(TestStartup(root) is { Enabled:true, OtherVersion:false } && Directory.GetFiles(folder).Length == 1,
              "switch version updates a single shortcut");
        var stalePrompt=TestStartup(root,"舊版");
        bool cancelled=false;
        try { stalePrompt.RepairOnLaunch((_,_)=>{File.Delete(file);return true;}); }
        catch(IOException) { cancelled=true; }
        Check(cancelled && !File.Exists(file),"startup removed during confirmation stays off");
        old=TestStartup(root,"舊版");
        old.Enabled=true;old.Save(()=>{});
        File.Delete(old.Target!);
        var repair=TestStartup(root);
        Check(repair.RepairOnLaunch(Unexpected) && !repair.OtherVersion && TestStartup(root).Target==currentPath,
            "missing old executable repairs real shortcut silently");
        Check(!TestStartup(root).RepairOnLaunch(Unexpected) && Directory.GetFiles(folder).Length==1,"repair is idempotent");
        var relocation=Directory.CreateDirectory(Path.Combine(root,"portable move")).FullName;
        var from=TestStartup(relocation,"原位置");
        string source=Directory.CreateDirectory(Path.Combine(relocation,"原位置 PixelGrab")).FullName;
        File.WriteAllText(Path.Combine(source,"PixelGrab.exe"),"isolated mock");
        from.Enabled=true;from.Save(()=>{});
        Directory.Move(source,Path.Combine(relocation,"新版 PixelGrab"));
        var relocated=TestStartup(relocation);
        if(relocated.OtherVersion) Check(relocated.RepairOnLaunch(Unexpected),"repair missing old folder");
        Check(TestStartup(relocation) is { Enabled:true, OtherVersion:false, Error:null },
            "moving a whole portable folder keeps the login shortcut working");
        Directory.CreateDirectory(old.Target!);
        Check(!TestStartup(root,"舊版").RepairOnLaunch(Unexpected),"invalid current executable cannot replace a shortcut");
        var stale = TestStartup(root);
        stale.Enabled = false;
        File.WriteAllText(file, "foreign");
        bool blocked = false;
        try { stale.Save(() => {}); } catch (IOException) { blocked = true; }
        Check(blocked && TestStartup(root).Error != null && !TestStartup(root).RepairOnLaunch(Unexpected) && File.ReadAllText(file) == "foreign",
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
