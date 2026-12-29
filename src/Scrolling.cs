using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;

namespace PixelGrab;

internal sealed class MonitorBar : Window
{
    readonly TextBlock label = UI.Text("", 13, UI.Ink, true);
    readonly TaskCompletionSource<bool> end = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(80) };
    public Task<bool> Finished => end.Task;
    public string Message
    {
        set
        {
            label.Text=value;
            label.Foreground=value.Contains(L.T("暫停")) || value.Contains(L.T("容量將滿"))?UI.Brush("#AC4900"):
                value.Contains("REC")?UI.Skin.Danger:UI.Skin.Text;
        }
    }
    public MonitorBar(Rectangle target, string action, Action<bool>? pause = null)
    {
        UI.Surface(this, "PixelGrab", pause == null ? 424 : 370, pause==null?60:52);
        ShowActivated = false; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false; Topmost = true;
        var host = new DockPanel { Margin = new Thickness(12, 7, 8, 7) };
        if(pause==null)
        {
            UI.Dock(host, UI.Btn(action, () => Finish(true), true), Dock.Right);
            UI.Dock(host, UI.Btn(L.T("取消"), () => Finish(false)), Dock.Right);
            UI.Dock(host, UI.Skin.Logo(25).Space(0, 0, 9, 0), Dock.Left);
        }
        else
        {
            UI.Dock(host,UI.Skin.Logo(22).Space(0,0,6,0),Dock.Left);
            var discard=EditorIcons.Compact(L.T("取消"),()=>Finish(false),L.T("捨棄錄製  Esc"));
            discard.Margin=new Thickness(12,2,1,2);
            UI.Dock(host,discard,Dock.Right);
            var stop=EditorIcons.Compact(L.T("停止"),()=>Finish(true),L.T("停止並儲存 GIF，再按錄製快捷鍵也可以停止"),true);
            UI.SetPrimary(stop,true);
            UI.Dock(host,stop,Dock.Right);
            bool paused=false;
            var key=EditorIcons.Compact(L.T("暫停"),()=>{});
            key.Click+=(_,_)=> {
                paused=!paused;
                string name=paused?L.T("繼續"):L.T("暫停");
                key.Content=EditorIcons.Icon(name,key,17);
                key.ToolTip=name;
                System.Windows.Automation.AutomationProperties.SetName(key,name);
                pause(paused);
            };
            UI.Dock(host,key,Dock.Right);
            label.TextWrapping=TextWrapping.NoWrap;
            label.VerticalAlignment=VerticalAlignment.Center;
            label.TextTrimming=TextTrimming.CharacterEllipsis;
        }
        host.Children.Add(label);
        var frame = new Border { Child = host, BorderThickness = new Thickness(2, 2, 3, 4) };
        frame.SetResourceReference(Border.BorderBrushProperty, "Line");
        Content = frame;
        SourceInitialized += (_, _) =>
        {
            IntPtr h = new WindowInteropHelper(this).Handle;
            if(pause!=null && Desktop.RegisterHotKey(h,89,0x4000,27))
            {
                var source=HwndSource.FromHwnd(h);
                source.AddHook((IntPtr hwnd,int msg,IntPtr id,IntPtr data,ref bool handled)=>
                {
                    if(msg==0x312 && (int)id==89) { handled=true; Dispatcher.BeginInvoke(new Action(()=>Finish(false))); }
                    return IntPtr.Zero;
                });
                Closing+=(_,_)=>Desktop.UnregisterHotKey(h,89);
                timer.Stop();
            }
            Desktop.GetWindowRect(h, out var r); var size = r.Bounds.Size;
            var work = F.Screen.FromRectangle(target).WorkingArea;
            int x = Compat.Clamp(target.Right - size.Width, work.Left, Math.Max(work.Left, work.Right - size.Width));
            int y = target.Top - size.Height - 8 >= work.Top ? target.Top - size.Height - 8 :
                target.Bottom + size.Height + 8 <= work.Bottom ? target.Bottom + 8 : work.Top;
            if (pause != null && target.IntersectsWith(new Rectangle(x,y,size.Width,size.Height)))
            {
                if(target.Left-size.Width-8>=work.Left) x=target.Left-size.Width-8;
                else if(target.Right+8+size.Width<=work.Right) x=target.Right+8;
                else if(!Desktop.SetWindowDisplayAffinity(h,0x11))
                { Dispatcher.BeginInvoke(new Action(()=> { Finish(false); UI.Error(L.T("無法排除控制列，請縮小錄製範圍。")); })); }
            }
            Desktop.SetWindowPos(h, new IntPtr(-1), x, y, 0, 0, 0x11);
        };
        timer.Tick += (_, _) => { if ((Desktop.GetAsyncKeyState(27) & 0x8000) != 0) Finish(false); };
        timer.Start();
        Closed += (_, _) => { timer.Stop(); end.TrySetResult(false); };
    }
    public void Finish(bool keep)
    {
        if (end.TrySetResult(keep)) Close();
    }
}

internal sealed class Stitcher : IDisposable
{
    readonly List<Bitmap> pieces = [];
    int[] previous;
    readonly int width, height;
    public int Total { get; private set; }
    public int Count => pieces.Count;
    const int Samples = 64;
    public Stitcher(Bitmap first)
    {
        width = first.Width; height = first.Height; Total = height;
        if (width < 64 || height < 80) throw new ArgumentException(L.T("請選擇至少 64 × 80 像素的捲動內容區。"));
        previous = Signature(first); pieces.Add(new Bitmap(first));
    }
    static int[] Signature(Bitmap source)
    {
        int w = source.Width, h = source.Height;
        var result = new int[Samples * h]; var row = new int[w];
        var data = source.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < h; y++)
            {
                Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, w);
                for (int j = 0; j < Samples; j++) result[y * Samples + j] = row[(j + 2) * w / (Samples + 4)] & 0xFFFFFF;
            }
        }
        finally { source.UnlockBits(data); }
        return result;
    }
    // Match the bottom of the last accepted frame to the top of the next.
    public int Append(Bitmap next)
    {
        if (next.Width != width || next.Height != height) throw new ArgumentException(L.T("頁面尺寸變更"));
        var sig = Signature(next);
        double best = .028;
        int shift = -1;
        for (int d = 0; d < height * 4 / 5; d++)
        {
            int bad = 0, seen = 0, step = Math.Max(1, (height - d) / 96);
            for (int y = 1; y < height - d; y += step)
            {
                for (int j = 0; j < Samples; j++)
                {
                    if (previous[(y + d) * Samples + j] != sig[y * Samples + j]) bad++;
                    seen++;
                }
                if (bad > (height - d + step) / step * Samples * best) break;
            }
            if (seen == 0) continue;
            double score = (double)bad / seen;
            if (score < best) { best = score; shift = d; }
            if (best == 0) break;
        }
        if (shift <= 0) return shift;
        if (Total + shift > 32000 || (long)(Total + shift) * width > 60000000) throw new InvalidOperationException(L.T("長圖已達上限，請完成並另開一張。"));
        pieces.Add(next.Clone(new Rectangle(0, height - shift, width, shift), PixelFormat.Format32bppArgb));
        Total += shift; previous = sig; return shift;
    }
    public Bitmap Combine()
    {
        var output = new Bitmap(width, Total); using var g = Graphics.FromImage(output);
        int y = 0; foreach (var piece in pieces) { g.DrawImageUnscaled(piece, 0, y); y += piece.Height; }
        return output;
    }
    public void Dispose() { foreach (var piece in pieces) piece.Dispose(); }
    public static async Task<Bitmap?> Run(Rectangle bounds)
    {
        using var first = Desktop.Grab(bounds);
        using var stitch = new Stitcher(first);
        var bar = new MonitorBar(bounds, L.T("完成")) { Message = L.T("慢慢向下捲動，保留重疊區") };
        bar.Show();
        try
        {
            while (!bar.Finished.IsCompleted)
            {
                await Task.WhenAny(bar.Finished, Task.Delay(370));
                if (bar.Finished.IsCompleted) break;
                using var frame = Desktop.Grab(bounds);
                int result;
                try { result = stitch.Append(frame); }
                catch (InvalidOperationException) { bar.Message = L.T("已達長度上限，請按完成"); break; }
                bar.Message = result < 0 ? L.T("無重疊，請往回捲一點") : L.F("已接合 {0} 段  ·  {1} px", stitch.Count, stitch.Total);
            }
            if (!await bar.Finished) return null;
            if (stitch.Count == 1) throw new InvalidOperationException(L.T("沒有可接合的畫面。請排除固定頁首、捲動條，每次往下捲少於半頁並稍作停留。"));
            return stitch.Combine();
        }
        finally { bar.Finish(false); }
    }
}
