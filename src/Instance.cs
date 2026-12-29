using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace PixelGrab;

// The desktop mutex stays alive until controller disposal has saved settings
// and released all hotkeys. A second short lease serializes launchers.
internal sealed class Instance : F.NativeWindow, IDisposable
{
    const int RequestExit=0x8000+742;
    static readonly IntPtr MessageOnly=new(-3);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string? cls,string title);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out int pid);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern IntPtr SendMessageTimeout(IntPtr hwnd,int msg,IntPtr w,IntPtr l,uint flags,uint timeout,out IntPtr reply);

    readonly Mutex desktop;
    internal Func<bool>? ExitRequested;
    Instance(Mutex owner,string title)
    {
        desktop=owner;
        CreateHandle(new F.CreateParams {Caption=title,Parent=MessageOnly});
    }
    protected override void WndProc(ref F.Message m)
    {
        if(m.Msg!=RequestExit){base.WndProc(ref m);return;}
        m.Result=ExitRequested?.Invoke()==true ? new IntPtr(1) : IntPtr.Zero;
    }
    public void Dispose(){DestroyHandle();desktop.Dispose();}

    internal static Instance? Start(bool login,string executable,string name=@"Local\PixelGrab.Desktop")
    {
        using var gate=new Mutex(false,name+".Launch",out bool alone);
        if(!alone)return null;
        string title=name+".Handoff";
        var owner=new Mutex(false,name,out bool first);
        if(!first)
        {
            owner.Dispose();
            if(login)return null;
            var window=FindWindowEx(MessageOnly,IntPtr.Zero,null,title);
            if(window==IntPtr.Zero || GetWindowThreadProcessId(window,out int pid)==0)
                throw new InvalidOperationException(L.T("正在執行的版本尚未支援自動交接或正在啟動。請先從系統匣結束 PixelGrab，再開啟此版本。"));
            using var running=Process.GetProcessById(pid);
            string path=running.MainModule?.FileName??throw new IOException(L.T("無法確認執行中的 PixelGrab 位置。"));
            bool same=string.Equals(path,executable,StringComparison.OrdinalIgnoreCase);
            if(SendMessageTimeout(window,RequestExit,IntPtr.Zero,IntPtr.Zero,2,3000,out var reply)==IntPtr.Zero)
                throw new IOException(L.T("PixelGrab 未回應，請確認程式狀態後再試。"));
            if(reply==IntPtr.Zero)
                throw new InvalidOperationException(L.T("PixelGrab 尚有工作進行中。請先完成擷取、錄製或編輯，關閉設定與對話框後再試。"));
            if(!running.WaitForExit(12000))throw new IOException(L.T("PixelGrab 仍在結束中，請稍後再試。"));
            if(same)return null;
            owner=new Mutex(false,name,out first);
            if(!first){owner.Dispose();return null;}
        }
        try{return new Instance(owner,title);}
        catch{owner.Dispose();throw;}
    }
}
