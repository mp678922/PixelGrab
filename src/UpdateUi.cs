using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
namespace PixelGrab;

internal sealed partial class Controller
{
    DispatcherTimer? updateTimer;
    ReleaseInfo? available;
    bool updating,disposed;
    DateTime retryAfter;
    [StructLayout(LayoutKind.Sequential)] struct LastInput {public uint Size,Tick;}
    [DllImport("user32")] static extern bool GetLastInputInfo(ref LastInput data);
    static bool Idle()
    {
        var info=new LastInput{Size=8};
        return GetLastInputInfo(ref info) && unchecked((uint)Environment.TickCount-info.Tick)>=120000;
    }
    internal void StartUpdates()
    {
        if(trial)return;
        updateTimer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(20)};
        updateTimer.Tick+=(_,_)=>{
            updateTimer.Interval=TimeSpan.FromMinutes(5);
            if(p.UpdateMode==2 || busy || updating || disposed || DateTime.UtcNow<retryAfter)return;
            if(Updates.Due || (available!=null && p.UpdateMode==1 && Idle()))CheckUpdate(false);
        };
        updateTimer.Start();
    }
    bool CanUpdate()=>!disposed && !busy && !printScreen.Busy && !PinWindow.Any && shelf?.Combining!=true &&
        !Application.Current.Dispatcher.HasShutdownStarted &&
        !Application.Current.Windows.OfType<Window>().Any(w=>w.IsVisible && w is not (PixelGrab.Shelf or CaptureTip));
    async void CheckUpdate(bool manual)
    {
        if(updating || trial || disposed)return;
        updating=true;
        try
        {
            if(manual && settings!=null)settings.Cursor=System.Windows.Input.Cursors.Wait;
            var found=await Task.Run(async ()=>{
                Updates.Clean();
                var latest=await Updates.Latest().ConfigureAwait(false);
                Updates.Checked();return latest;
            });
            if(disposed || !manual && p.UpdateMode==2)return;
            if(settings!=null)settings.Cursor=null;
            if(found.Number<=Updates.Current)
            {
                if(available!=null){available=null;SetMenu();}
                if(manual)MessageBox.Show("目前已是最新版本 "+Updates.Current,"PixelGrab");
                return;
            }
            bool changed=available?.version!=found.version;
            available=found;
            if(changed)
            {
                SetMenu();Updates.Log("發現新版 "+found.version);
                if(!manual)Notice($"可更新至 {found.version}，請從系統匣右鍵選單查看。");
            }
            if(manual)
            {
                string save=settings==null?"":"將一併套用目前設定。";
                string notes=found.notes.Replace("### ","").Trim();
                if(notes.Length>700)notes=notes.Substring(0,700)+"…";
                if(MessageBox.Show($"PixelGrab {Updates.Current} → {found.version}   ·   {found.size/1024} KiB\n\n{notes}\n\n{save}現在更新並重新啟動嗎？",
                    "PixelGrab 更新",MessageBoxButton.YesNo,MessageBoxImage.Information,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                settings?.Save();
            }
            else if(p.UpdateMode!=1 || !Idle() || shelf?.IsVisible==true)return;
            if(!CanUpdate())
            {
                if(manual)UI.Error("請先完成擷取或編輯，關閉釘圖和其他視窗後再更新。");
                return;
            }
            if(manual)Notice("正在下載並驗證 PixelGrab "+found.version);
            string folder=await Task.Run(()=>Updates.Prepare(found));
            if(!CanUpdate() || !manual && (p.UpdateMode!=1 || !Idle() || shelf?.IsVisible==true))
            {
                if(manual && !disposed)Notice("仍有工作進行中。完成後可從系統匣重新更新。");
                return;
            }
            Updates.Handoff(folder);
            ExitApplication();
        }
        catch(Exception ex)
        {
            retryAfter=DateTime.UtcNow.AddHours(3);
            Updates.Log("更新未完成 "+ex.Message);
            if(manual && !disposed && MessageBox.Show("更新未完成，現有版本可繼續使用。\n"+ex.Message+"\n\n開啟 GitHub 下載頁？",
                "PixelGrab",MessageBoxButton.YesNo,MessageBoxImage.Warning)==MessageBoxResult.Yes)
                try{UI.ShowFile(Updates.Releases);}catch(Exception e){UI.Error(e.Message);}
        }
        finally{if(settings!=null)settings.Cursor=null;updating=false;}
    }
}
