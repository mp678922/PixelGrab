using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Threading;
using PixelGrab;

internal static partial class Checks
{
    sealed class FakeKeyboard(SnippingSetting original, Bindings? input = null, WindowsPrintScreen? native = null) : IPrintScreenSystem
    {
        public SnippingSetting Setting = original;
        public bool Bound, RejectChanges, RejectRelease;
        public int ConflictAttempts, Calls, Writes, Starts;
        public string ListenerStatus => Listening ? "已啟用單鍵接收及 Windows 快捷鍵" : "";
        public bool Listening;
        PrintScreenListener? listener;
        public void RefreshListener()
        {
            if (!Bound) throw new InvalidOperationException("unexpected listener activation");
            listener?.Dispose();
            if (native != null)
            {
                native.RefreshListener();
                if (!native.ListenerStatus.StartsWith("已啟用")) throw new InvalidOperationException(native.ListenerStatus);
            }
            else if (input != null) listener = new PrintScreenListener(input.DeliverPrintScreen);
            Listening = true;
            Starts++;
        }
        public SnippingSetting Read() => Setting;
        public void Change(SnippingSetting expected, SnippingSetting next)
        {
            if (Setting != expected || RejectChanges) throw new IOException("change denied");
            Setting = next;
            Writes++;
        }
        public int Register()
        {
            Calls++;
            if (Bound || Calls <= ConflictAttempts) return 1409;
            if (native != null)
            {
                int error = native.Register();
                if (error != 0) throw new InvalidOperationException($"Print Screen already in use or unavailable ({error})");
            }
            Bound = true;
            return 0;
        }
        public void Unregister()
        {
            if (!Bound || RejectRelease) throw new IOException("unregister denied");
            listener?.Dispose();
            listener = null;
            native?.Unregister();
            Listening = Bound = false;
        }
    }

    [DllImport("user32")] static extern uint GetClipboardSequenceNumber();

    // Explicit desktop-only check. Use VK_SNAPSHOT, but route it to a test counter,
    // never to a screen grab. Neither Windows settings nor the real journal are touched.
    static void CheckPrintInput(string root, bool register)
    {
        using var keys = new Bindings();
        var native = register ? new WindowsPrintScreen(keys) : null;
        var before = native?.Read();
        var keyboard = new FakeKeyboard(SnippingSetting.SystemDefault, keys, native);
        var control = new PrintScreenControl(root, keyboard);
        int received = 0, captures = 0;
        keys.PrintScreenPressed += source =>
        {
            received++;
            control.OnPressed(Desktop.OtherAppInForeground(), source);
        };
        control.CaptureRequested += _ => captures++;
        void Pump()
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            timer.Tick += (_, _) => frame.Continue = false;
            timer.Start();
            try { Dispatcher.PushFrame(frame); }
            finally { timer.Stop(); }
        }
        void Simulate()
        {
            if (!keyboard.Listening || !control.Ready || PrintScreenListener.Modified() || !Desktop.OtherAppInForeground())
                throw new InvalidOperationException("Input check requires a background test and no modifiers");
            keybd_event(0x2c, 0x37, 1, 0);
            keybd_event(0x2c, 0x37, 1, 0); // typematic repeat
            keybd_event(0x2c, 0x37, 3, 0);
        }
        var clipboard = GetClipboardSequenceNumber();
        try
        {
            control.TakeAsync(Mode.Region).GetAwaiter().GetResult();
            control.Test(true);
            Simulate();
            Pump();
            Check(received == 1 && control.Verified && captures == 0 && control.LastSignal.Contains("單鍵接收"),
                "Windows VK_SNAPSHOT reaches background wizard exactly once without capture");
            Simulate();
            Pump();
            Check(received == 2 && captures == 1, "next VK_SNAPSHOT routes to one capture request");
            Simulate();
            control.Return();
            Pump();
            Check(!keyboard.Listening && received == 2 && captures == 1, "return cancels queued VK_SNAPSHOT delivery");
            Check(clipboard == GetClipboardSequenceNumber(), "clipboard unchanged during VK_SNAPSHOT input check");
            if (native != null)
            {
                Check(before == native.Read(), "Windows setting unchanged during native registration");
                Check(native.Register() == 0, "native Print Screen is available again after return");
                native.Unregister();
            }
        }
        finally { control.Return(); }
    }

    static async Task CheckPrintScreen(string root)
    {
        var key = new PrintScreenPress();
        Check(key.Handle(false, false) == PrintScreenPress.Result.Capture &&
              key.Handle(false, false) == PrintScreenPress.Result.Suppress &&
              key.Handle(true, false) == PrintScreenPress.Result.Suppress, "hold PrtSc triggers exactly once");
        Check(key.Handle(false, true) == PrintScreenPress.Result.Modified &&
              key.Handle(false, false) == PrintScreenPress.Result.Pass &&
              key.Handle(true, false) == PrintScreenPress.Result.Pass, "modified key passes through even after modifier release");
        Check(key.Handle(false, false) == PrintScreenPress.Result.Capture &&
              key.Handle(true, true) == PrintScreenPress.Result.Suppress, "late modifier does not leak release");
        Check(key.Handle(true, false) == PrintScreenPress.Result.Capture &&
              key.Handle(true, true) == PrintScreenPress.Result.Modified, "release-only PrtSc and modifier handling");
        string NewPath() => Path.Combine(root, "print", Guid.NewGuid().ToString("N"));
        foreach (var original in Compat.Values<SnippingSetting>())
        {
            string path = NewPath();
            var keyboard = new FakeKeyboard(original);
            var first = new PrintScreenControl(path, keyboard);
            await first.StartAsync();
            Check(!first.Ready && keyboard.Writes == 0 && keyboard.Calls == 0, "no takeover without opt-in " + original);
            await first.TakeAsync(Mode.Window);
            await first.TakeAsync(Mode.All);
            Check(first.Ready && first.Capture == Mode.Window && keyboard.Calls == 1 &&
                keyboard.Writes == 0 && keyboard.Setting == original && first.Original == original, "acquire once " + original);
            Mode? capture = null;
            int reports = 0;
            first.TestFinished += _ => reports++;
            first.CaptureRequested += m => capture = m;
            Check(keyboard.Listening && keyboard.Starts == 1, "direct input requires a successful registration");
            first.OnPressed(true, PrintScreenSource.Modified);
            Check(capture == null && !first.Verified && first.LastSignal == "", "modified PrtSc never captures or verifies");
            first.Test(true);
            first.OnPressed(true, PrintScreenSource.Modified);
            first.Test(false, timedOut: true);
            Check(first.NeedsHelp && first.Message.Contains("組合鍵") && reports == 1 && !first.Verified, "modifier-only timeout diagnosis");
            first.Test(true);
            first.OnPressed(false, PrintScreenSource.Direct);
            first.Test(false, timedOut: true);
            Check(first.Message.Contains("只在 PixelGrab") && reports == 2, "foreground-only timeout diagnosis");
            first.Test(true);
            first.OnPressed(false);
            Check(first.Testing && !first.Verified && capture == null, "foreground-only is not a pass");
            first.OnPressed(true, PrintScreenSource.Direct);
            Check(!first.Testing && first.Verified && capture == null, "test consumes background hotkey without a capture");
            first.Test(false, timedOut: true);
            Check(first.LastSignal.Contains("單鍵接收") && reports == 3 && first.Verified && keyboard.Starts == 4,
                "listener refreshed, direct pass reported once, late timeout ignored");
            first.OnPressed(true);
            Check(capture == Mode.Window && first.LastSignal.Contains("Windows 快捷鍵"), "Windows fallback dispatches selected mode");
            first.Test(true);
            first.Test(false, timedOut: true);
            Check(first.NeedsHelp && !first.Verified && !first.Testing && first.Ready && first.Message.Contains("Fn + PrtSc"), "no key timeout does not claim background verification");
            first.Shutdown();
            Check(!keyboard.Listening && !keyboard.Bound && keyboard.Setting == original, "normal exit restores " + original);
            var second = new PrintScreenControl(path, keyboard);
            await second.StartAsync();
            Check(second.Ready && second.Capture == Mode.Window && second.Original == original, "reacquire on launch");
            second.Return();
            second.Return();
            await new PrintScreenControl(path, keyboard).StartAsync();
            Check(!keyboard.Listening && !keyboard.Bound && keyboard.Setting == original && !second.HasClaim && keyboard.Calls == 2,
                "return and stop auto-acquiring " + original);
            if (original == SnippingSetting.Disabled) Check(keyboard.Writes == 0, "already disabled setting is never rewritten");
        }
        var fake = new FakeKeyboard(SnippingSetting.Enabled) { ConflictAttempts = 10 };
        var current = new PrintScreenControl(NewPath(), fake);
        try { await current.TakeAsync(Mode.Region); } catch (InvalidOperationException) { }
        Check(!current.HasClaim && !current.Ready && fake.Starts == 0 && fake.Calls == 4 && fake.Setting == SnippingSetting.Enabled,
            "conflict rolls back after retries");
        fake.ConflictAttempts = 0;
        fake.RejectChanges = true;
        await current.TakeAsync(Mode.Region);
        Check(current.Ready && fake.Bound && fake.Writes == 0, "session works without registry write access");
        fake.RejectRelease = true;
        try { current.Return(); } catch (IOException) { }
        Check(current.HasClaim && fake.Bound && fake.Setting == SnippingSetting.Enabled, "release failure retains recovery data");
        fake.RejectRelease = false;
        current.Return();
        Check(!current.HasClaim && !fake.Bound && fake.Setting == SnippingSetting.Enabled, "retry after release failure");

        var path2 = NewPath();
        fake = new FakeKeyboard(SnippingSetting.SystemDefault);
        current = new PrintScreenControl(path2, fake);
        await current.TakeAsync(Mode.Region);
        fake.Bound = false; // OS released the hotkey on an abnormal process exit.
        var restart = new PrintScreenControl(path2, fake);
        await restart.StartAsync();
        Check(restart.Ready && restart.Original == SnippingSetting.SystemDefault, "crash recovery retains absent original");
        Check(fake.Writes == 0, "crash leaves snipping unchanged");
        restart.Return();
        File.WriteAllText(Path.Combine(path2,"print-screen.json"), """{"Original":"SystemDefault","Phase":"Active","Capture":"Free"}""");
        fake.Setting = SnippingSetting.Disabled;
        fake.RejectChanges = true;
        try { await new PrintScreenControl(path2,fake).StartAsync(); } catch (IOException) { }
        Check(File.Exists(Path.Combine(path2,"print-screen.json")) && !fake.Bound, "failed legacy restore retains journal");
        fake.RejectChanges = false;
        var repair = new PrintScreenControl(path2, fake);
        await repair.StartAsync();
        Check(fake.Setting == SnippingSetting.SystemDefault && repair.Ready && repair.Capture == Mode.Free && fake.Writes == 1, "legacy crash restores Windows before session");
        fake.Setting = SnippingSetting.Enabled;
        repair.Return();
        Check(!fake.Bound && fake.Setting == SnippingSetting.Enabled && fake.Writes == 1, "do not overwrite a new external setting");
        File.WriteAllText(Path.Combine(path2,"print-screen.json"), """{"Original":"Enabled","Phase":"Returning","Capture":"Region"}""");
        fake.Setting = SnippingSetting.Disabled;
        await new PrintScreenControl(path2, fake).StartAsync();
        Check(!fake.Bound && fake.Setting == SnippingSetting.Enabled, "interrupted legacy return completes on restart");

        string broken = NewPath();
        Directory.CreateDirectory(broken);
        File.WriteAllText(Path.Combine(broken, "print-screen.json"), "{}");
        var corrupt = new PrintScreenControl(broken, fake);
        bool rejected = false;
        try { await corrupt.StartAsync(); } catch (System.Text.Json.JsonException) { rejected = true; }
        Check(rejected && !fake.Bound && !corrupt.HasClaim, "invalid backup does not change the system");
    }

    static void RenderWizard(string root)
    {
        var keyboard = new FakeKeyboard(SnippingSetting.SystemDefault);
        var service = new PrintScreenControl(Path.Combine(root, "wizard"), keyboard);
        var window = new PrintScreenWizard(service);
        Capture(window, root, "wizard");
        service.TakeAsync(Mode.Region).GetAwaiter().GetResult();
        service.SetCapture(Mode.Free);
        Check(service.Capture == Mode.Free && keyboard.Bound && service.Ready, "switch capture while claimed");
        service.Test(true);
        service.SetCapture(Mode.Window);
        Check(service.Capture == Mode.Free, "ignore mode change during background test");
        Capture(window, root, "wizard-test");
        service.OnPressed(true, PrintScreenSource.Direct);
        Capture(window, root, "wizard-done");
        service.SetCapture(Mode.Region);
        Check(service.Verified, "mode switch retains background verification");
        service.Return();
        Check(keyboard.Setting == SnippingSetting.SystemDefault && !keyboard.Bound,"restore after switching mode");
        window.Close();
    }
}
