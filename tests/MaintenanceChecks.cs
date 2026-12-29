using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using PixelGrab;
using W=System.Windows;

internal static partial class Checks
{
    static int MaintenanceChild(string token)
    {
        string name=@"Local\PixelGrab.Checks."+Guid.ParseExact(token,"N").ToString("N");
        using var ready=EventWaitHandle.OpenExisting(name+".ready");
        using var block=EventWaitHandle.OpenExisting(name+".block");
        using var instance=Instance.Start(false,System.Windows.Forms.Application.ExecutablePath,name);
        if(instance==null)return 2;
        var app=new W.Application { ShutdownMode=W.ShutdownMode.OnExplicitShutdown };
        UI.Init();
        using var controller=new Controller(new Storage(Path.Combine(Environment.CurrentDirectory,"isolated")),trial:true);
        instance.ExitRequested=()=>!block.WaitOne(0) && controller.ExitForMaintenance();
        var deadline=new System.Windows.Threading.DispatcherTimer {Interval=TimeSpan.FromSeconds(20)};
        deadline.Tick+=(_,_)=>app.Shutdown(3);
        app.Startup+=(_,_)=>{deadline.Start();ready.Set();};
        return app.Run();
    }
    static void CheckMaintenance(string root)
    {
        string token=Guid.NewGuid().ToString("N"),name=@"Local\PixelGrab.Checks."+token;
        using var ready=new EventWaitHandle(false,EventResetMode.AutoReset,name+".ready");
        using var block=new EventWaitHandle(false,EventResetMode.ManualReset,name+".block");
        string exe=System.Windows.Forms.Application.ExecutablePath;
        string folder=Directory.CreateDirectory(Path.Combine(root,"舊版 測試")).FullName;
        string copy=Path.Combine(folder,Path.GetFileName(exe));
        foreach(string file in Directory.GetFiles(AppDomain.CurrentDomain.BaseDirectory))
            if(file.EndsWith(".dll") || file.EndsWith(".exe") || file.EndsWith(".config"))
                File.Copy(file,Path.Combine(folder,Path.GetFileName(file)));
        Process Child(string path)
        {
            var process=Process.Start(new ProcessStartInfo(path,"--maintenance-child "+token)
                {UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=folder})!;
            Check(ready.WaitOne(10000),"74 isolated instance ready");
            return process;
        }
        using(var old=Child(exe))
        {
            using var login=Instance.Start(true,exe,name);
            Check(login==null && !old.HasExited,"74 duplicate login leaves running instance alone");
            block.Set();
            bool refused=false;
            try{using var pending=Instance.Start(false,exe,name);}
            catch(InvalidOperationException){refused=true;}
            Check(refused && !old.HasExited,"74 a refused maintenance request preserves the active instance");
            block.Reset();
            using var closed=Instance.Start(false,exe,name);
            Check(closed==null && old.HasExited && old.ExitCode==0,"74 same executable exits without relaunch");
        }
        using(var old=Child(copy))
        {
            using var next=Instance.Start(false,exe,name);
            Check(next!=null && old.HasExited && old.ExitCode==0,"74 different folder takes over only after clean shutdown");
            using var unlocked=File.Open(copy,FileMode.Open,FileAccess.ReadWrite,FileShare.None);
            Check(unlocked.Length>0,"74 old executable can be replaced");
        }
        using var legacy=new Mutex(false,name);
        bool warned=false;
        try{using var pending=Instance.Start(false,exe,name);}
        catch(InvalidOperationException){warned=true;}
        Check(warned,"74 pre-handoff version requires a manual tray exit");
    }
}
