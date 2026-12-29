using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;

namespace PixelGrab;

internal enum SnippingSetting { SystemDefault, Enabled, Disabled }

internal interface IPrintScreenSystem
{
    SnippingSetting Read();
    void Change(SnippingSetting expected, SnippingSetting next);
    int Register();
    void RefreshListener();
    string ListenerStatus { get; }
    void Unregister();
}

internal sealed class WindowsPrintScreen(Bindings keys) : IPrintScreenSystem
{
    const string Keyboard = @"Control Panel\Keyboard";
    const string ValueName = "PrintScreenKeyForSnippingEnabled";
    PrintScreenListener? listener;
    public string ListenerStatus { get; private set; } = "";

    [DllImport("user32", CharSet = CharSet.Unicode)]
    static extern nint SendMessageTimeout(nint hwnd, uint msg, nuint wParam, string lParam,
        uint flags, uint timeout, out nuint result);

    static SnippingSetting ReadValue(RegistryKey key)
    {
        if (!key.GetValueNames().Contains(ValueName, StringComparer.OrdinalIgnoreCase))
            return SnippingSetting.SystemDefault;
        if (key.GetValueKind(ValueName) == RegistryValueKind.DWord && key.GetValue(ValueName) is int value)
        {
            if (value == 0) return SnippingSetting.Disabled;
            if (value == 1) return SnippingSetting.Enabled;
        }
        throw new InvalidDataException(L.T("Windows 剪取設定格式無法辨識，已停止變更。"));
    }

    public SnippingSetting Read()
    {
        using var key = Registry.CurrentUser.OpenSubKey(Keyboard)
            ?? throw new IOException(L.T("讀不到目前使用者的鍵盤設定。"));
        return ReadValue(key);
    }

    public void Change(SnippingSetting expected, SnippingSetting next)
    {
        using (var key = Registry.CurrentUser.OpenSubKey(Keyboard, writable: true)
            ?? throw new IOException(L.T("無法寫入目前使用者的鍵盤設定。")))
        {
            if (ReadValue(key) != expected) throw new IOException(L.T("鍵盤設定已變更，請重新確認。"));
            if (next == SnippingSetting.SystemDefault) key.DeleteValue(ValueName, false);
            else key.SetValue(ValueName, next == SnippingSetting.Enabled ? 1 : 0, RegistryValueKind.DWord);
            if (ReadValue(key) != next) throw new IOException(L.T("無法確認 Windows 已套用鍵盤設定。"));
        }
        // Notify the shell without restarting Explorer or requiring a sign-out.
        SendMessageTimeout(new IntPtr(0xffff), 0x1a, 0, Keyboard, 0x0002, 100, out _);
    }

    public int Register()
    {
        if (Desktop.RegisterHotKey(keys.Handle, Bindings.PrintScreenId, 0x4000, (uint)F.Keys.PrintScreen))
            return 0;
        int error = Marshal.GetLastWin32Error();
        return error == 0 ? -1 : error;
    }

    public void RefreshListener()
    {
        listener?.Dispose();
        listener = null;
        try
        {
            listener = new PrintScreenListener(keys.DeliverPrintScreen);
            ListenerStatus = L.T("已啟用單鍵接收及 Windows 快捷鍵");
        }
        catch (Win32Exception e)
        {
            ListenerStatus = L.F("單鍵接收無法啟動（{0}），僅使用 Windows 快捷鍵", e.NativeErrorCode);
        }
    }

    public void Unregister()
    {
        listener?.Dispose();
        listener = null;
        ListenerStatus = "";
        if (!Desktop.UnregisterHotKey(keys.Handle, Bindings.PrintScreenId))
            throw new Win32Exception(Marshal.GetLastWin32Error(), L.T("無法解除 Print Screen 註冊，請再試一次。"));
    }
}

internal enum ClaimPhase { Preparing, Active, Standby, Returning, Session }

internal sealed record PrintScreenClaim
{
    [JsonRequired] public SnippingSetting Original { get; init; }
    [JsonRequired] public ClaimPhase Phase { get; init; }
    [JsonRequired] public Mode Capture { get; init; }
}

// Separate from the settings dialog's editable copy. Persist the exact previous value
// before the first change so a failed registration or interrupted restore can be undone.
internal sealed class PrintScreenControl
{
    readonly string file;
    readonly IPrintScreenSystem system;
    static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter() } };
    PrintScreenClaim? claim;
    public bool Registered { get; private set; }
    public bool Busy { get; private set; }
    public bool HasClaim => claim != null;
    public bool Ready => Registered && claim?.Phase == ClaimPhase.Session;
    public Mode Capture => claim?.Capture ?? Mode.Region;
    public SnippingSetting? Original => claim?.Original;
    internal bool NeedsHelp { get; private set; }
    public bool Verified { get; private set; }
    public bool Testing { get; private set; }
    public string Message { get; private set; } = "";
    public string ListenerStatus => system.ListenerStatus;
    public string LastSignal { get; private set; } = "";
    bool foregroundOnly, modifiedOnly;
    public event Action? Changed;
    public event Action<Mode>? CaptureRequested;
    public event Action<string>? TestFinished;

    public PrintScreenControl(string root, IPrintScreenSystem system)
    {
        this.system = system;
        file = Path.Combine(root, "print-screen.json");
    }

    public SnippingSetting ReadSetting() => system.Read();

    void Save(PrintScreenClaim? next)
    {
        if (next == null) File.Delete(file);
        else
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            using (var stream = new FileStream(file + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, next, Json);
                stream.Flush(flushToDisk: true);
            }
            Compat.Move(file + ".tmp", file);
        }
        claim = next;
    }

    public async Task StartAsync()
    {
        if (Busy || HasClaim || !File.Exists(file)) return;
        var saved = JsonSerializer.Deserialize<PrintScreenClaim>(File.ReadAllText(file), Json);
        if (saved == null || !Compat.Defined(saved.Phase) || !Compat.Defined(saved.Original)
            || saved.Capture is < Mode.Region or > Mode.Scroll)
            throw new InvalidDataException(L.T("Print Screen 還原記錄無法辨識。未變更 Windows 設定。"));
        claim = saved;
        if (saved.Phase is ClaimPhase.Preparing or ClaimPhase.Returning)
        {
            Return();
            return;
        }
        // Only a pre-0.26 active claim may have left Windows snipping disabled.
        var current = system.Read();
        if (saved.Phase != ClaimPhase.Session)
        {
            if (current != (saved.Phase == ClaimPhase.Active ? SnippingSetting.Disabled : saved.Original))
            {
                Save(null);
                Message = L.T("已保留你在 Windows 做的變更。需要時請重新啟用 Print Screen。");
                Changed?.Invoke();
                return;
            }
            if (saved.Phase == ClaimPhase.Active && current != saved.Original)
                system.Change(current, saved.Original);
        }
        await RegisterAsync(saved with { Original = system.Read() });
    }

    public async Task TakeAsync(Mode mode)
    {
        if (Busy || HasClaim) return;
        if (File.Exists(file)) throw new IOException(L.T("有尚未處理的還原記錄，請先重新啟動 PixelGrab。"));
        if (mode is < Mode.Region or > Mode.Scroll) throw new ArgumentOutOfRangeException(nameof(mode));
        var original = system.Read();
        var next = new PrintScreenClaim { Original = original, Phase = ClaimPhase.Session, Capture = mode };
        await RegisterAsync(next);
    }

    async Task RegisterAsync(PrintScreenClaim next)
    {
        Busy = true;
        Message = L.T("正在註冊 Print Screen…");
        Changed?.Invoke();
        try
        {
            Save(next with { Phase = ClaimPhase.Session });
            int error = system.Register();
            for (int retry = 0; error == 1409 && retry < 3; retry++)
            {
                await Task.Delay(200);
                error = system.Register();
            }
            if (error != 0)
                throw new InvalidOperationException(error == 1409
                    ? L.T("Windows 或其他程式仍占用 Print Screen。請關閉衝突的快捷鍵後再試。")
                    : L.F("Print Screen 註冊失敗（Windows 錯誤 {0}）。", error));
            Registered = true;
            NeedsHelp=false;
            system.RefreshListener();
            Message = L.T("切到其他程式，按 Print Screen 就能開始截圖。");
        }
        catch (Exception error)
        {
            string reason = error.Message;
            try
            {
                if (Registered || claim?.Phase == ClaimPhase.Session) Restore(false);
                Message = reason + L.T(" 原有截圖功能仍可使用。");
            }
            catch (Exception rollback)
            {
                Message = reason + L.T(" 還原未完成，請關閉「使用 PixelGrab 截圖」重試。") + rollback.Message;
            }
            NeedsHelp=true;
            throw new InvalidOperationException(Message, error);
        }
        finally { Busy = false; Changed?.Invoke(); }
    }

    public void Return()
    {
        if (Busy || !HasClaim) return;
        Busy = true;
        try { Restore(false); }
        catch (Exception error) { Message = L.T("復原未完成，請重試。") + error.Message; throw; }
        finally { Busy = false; Changed?.Invoke(); }
    }

    public void Shutdown()
    {
        if (claim == null || claim.Phase == ClaimPhase.Standby) return;
        Restore(Ready && !Busy);
    }

    void Restore(bool resume)
    {
        var saved = claim!;
        if (!resume && saved.Phase == ClaimPhase.Active)
            Save(saved with { Phase = ClaimPhase.Returning });
        if (Registered) { system.Unregister(); Registered = false; }
        NeedsHelp=false;
        Verified = Testing = false;
        LastSignal = "";
        bool changedOutside = false;
        if (saved.Phase is not (ClaimPhase.Standby or ClaimPhase.Session))
        {
            var current = system.Read();
            if (current != SnippingSetting.Disabled) changedOutside = current != saved.Original || saved.Phase == ClaimPhase.Active;
            else if (saved.Original != SnippingSetting.Disabled)
                system.Change(SnippingSetting.Disabled, saved.Original);
        }
        if (!resume || changedOutside) Save(null);
        Message = changedOutside ? L.T("已解除註冊，保留在其他地方修改的鍵盤設定。") : L.T("已恢復 Print Screen 原本的功能。");
    }

    public void SetCapture(Mode capture)
    {
        if (!Ready || Testing || Busy || claim == null || capture == Capture) return;
        if (capture is < Mode.Region or > Mode.Scroll) throw new ArgumentOutOfRangeException(nameof(capture));
        Save(claim with { Capture = capture });
        Message = L.T("已切換為") + Preferences.Label(capture) + "。";
        Changed?.Invoke();
    }

    public void Test(bool enabled, bool timedOut = false)
    {
        if (!Ready || (timedOut && !Testing)) return;
        if (enabled)
        {
            // Reinstall for this test if Windows removed it or another shortcut took priority.
            system.RefreshListener();
            Verified = foregroundOnly = modifiedOnly = false;
            LastSignal = "";
        }
        Testing = enabled;
        NeedsHelp=timedOut;
        Message = Testing ? L.T("請切到另一個程式，單按 Print Screen。測試時 PixelGrab 不截圖。")
            : !timedOut ? L.T("測試已結束，按鍵恢復正常擷取。")
            : foregroundOnly ? L.T("只在 PixelGrab 視窗收到按鍵。請再測試，先切到其他程式再按。")
            : modifiedOnly ? L.T("只收到組合鍵。請放開 Ctrl、Alt、Shift 和 Windows 鍵後再測試。")
            : L.T("未收到 Print Screen。請再測試鍵盤的 Fn + PrtSc，或檢查鍵盤是否已改鍵。可先用一般截圖快捷鍵。");
        Changed?.Invoke();
        if (timedOut) TestFinished?.Invoke(Message);
    }

    public void OnPressed(bool inBackground, PrintScreenSource source = PrintScreenSource.HotKey)
    {
        if (Busy || !Ready) return;
        if (source == PrintScreenSource.Modified)
        {
            if (!Testing) return;
            modifiedOnly = true;
            LastSignal = L.T("收到組合鍵，已交由原程式處理");
            Message = L.T("請放開 Ctrl、Alt、Shift 和 Windows 鍵，單按 Print Screen。");
            Changed?.Invoke();
            return;
        }
        LastSignal = (source == PrintScreenSource.Direct ? L.T("單鍵接收") : L.T("Windows 快捷鍵"))
            + (inBackground ? L.T("  ·  背景") : L.T("  ·  前景"));
        if (Testing)
        {
            if (inBackground) { Verified = true; Testing = false; Message = L.T("測試通過。下次按 Print Screen 就會擷取。"); }
            else { foregroundOnly = true; Message = L.T("已收到按鍵。請切到其他程式再按一次，確認背景也能使用。"); }
            Changed?.Invoke();
            if (Verified) TestFinished?.Invoke(Message);
            return;
        }
        if (inBackground) { Verified = true; NeedsHelp=false; }
        Message = L.T("已收到 Print Screen，擷取方式為") + Preferences.Label(Capture) + "。";
        Changed?.Invoke();
        CaptureRequested?.Invoke(Capture);
    }
}
