using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;

namespace PixelGrab;

internal enum PrintScreenSource { HotKey, Direct, Modified }

// Keep the decision for a single PrtSc press until release. Ctrl/Shift/Alt/Win
// can be released in any order, and some keyboards only send the release.
internal sealed class PrintScreenPress
{
    internal enum Result { Pass, Modified, Capture, Suppress }
    bool? plain;

    public Result Handle(bool released, bool modified)
    {
        bool? previous = plain;
        if (released) plain = null;
        if (previous.HasValue) return previous.Value ? Result.Suppress : Result.Pass;
        if (!released) plain = !modified;
        return modified ? Result.Modified : Result.Capture;
    }
}

// Only installed for an active, user-requested Print Screen registration.
// Windows may accept RegisterHotKey without delivering WM_HOTKEY in the background.
// Keep the hook off the UI thread so rendering or encoding cannot delay keyboard input.
internal sealed class PrintScreenListener : IDisposable
{
    const int WH_KEYBOARD_LL = 13, VK_SNAPSHOT = 0x2c;
    delegate nint KeyboardProc(int code, nint message, nint data);
    [DllImport("user32", SetLastError = true)]
    static extern nint SetWindowsHookExW(int kind, KeyboardProc callback, nint module, uint threadId);
    [DllImport("user32")] static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32")] static extern nint CallNextHookEx(nint hook, int code, nint message, nint data);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern nint GetModuleHandle(string? name);

    readonly Thread thread;
    readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
    readonly TaskCompletionSource<Dispatcher> ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly PrintScreenPress press = new();
    readonly Action<PrintScreenSource> notify;
    volatile bool stopped;

    public PrintScreenListener(Action<PrintScreenSource> notify)
    {
        this.notify = notify;
        thread = new Thread(Listen) { IsBackground = true, Name = "PixelGrab.PrintScreen" };
        thread.Start();
        ready.Task.GetAwaiter().GetResult();
    }

    void Listen()
    {
        KeyboardProc callback = OnKey;
        nint hook = 0;
        try
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            hook = SetWindowsHookExW(WH_KEYBOARD_LL, callback, GetModuleHandle(null), 0);
            if (hook == 0) throw new Win32Exception(Marshal.GetLastWin32Error());
            ready.SetResult(dispatcher);
            Dispatcher.Run();
        }
        catch (Exception e) when (!ready.Task.IsCompleted) { ready.TrySetException(e); }
        finally
        {
            if (hook != 0) UnhookWindowsHookEx(hook);
            GC.KeepAlive(callback);
        }
    }

    static bool Held(int key) => Desktop.GetAsyncKeyState(key) < 0;
    internal static bool Modified() => Held(0x10) || Held(0x11) || Held(0x12) || Held(0x5b) || Held(0x5c);

    nint OnKey(int code, nint message, nint data)
    {
        // Ignore everything except VK_SNAPSHOT. No keyboard data is logged or stored.
        if (code == 0 && !stopped && Marshal.ReadInt32(data) == VK_SNAPSHOT)
        {
            bool released = message == 0x101 || message == 0x105;
            var result = press.Handle(released, Modified() || (Marshal.ReadInt32(data, 8) & 0x20) != 0);
            if (result is PrintScreenPress.Result.Capture or PrintScreenPress.Result.Modified)
            {
                var source = result == PrintScreenPress.Result.Capture ? PrintScreenSource.Direct : PrintScreenSource.Modified;
                ui.BeginInvoke(() => { if (!stopped) notify(source); });
            }
            // Don't also deliver a WM_HOTKEY for a press handled here.
            if (result is PrintScreenPress.Result.Capture or PrintScreenPress.Result.Suppress) return 1;
        }
        return CallNextHookEx(0, code, message, data);
    }

    public void Dispose()
    {
        if (stopped) return;
        stopped = true;
        ready.Task.GetAwaiter().GetResult().BeginInvokeShutdown(DispatcherPriority.Send);
        thread.Join();
    }
}
