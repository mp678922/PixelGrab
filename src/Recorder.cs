using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Text;

namespace PixelGrab;

internal static class Recorder
{
    internal static void Record(Stream output, Func<Bitmap> grab, Task<bool> finished, IProgress<TimeSpan> progress,
        RecordingOptions? options=null, RecordingState? state=null, Stopwatch? started=null)
    {
        var opt=options ?? new RecordingOptions();
        var session=state ?? new RecordingState();
        var gif = new GifWriter(output,opt.Loops,opt.Lite);
        int interval=(int)Math.Round(1000.0/Compat.Clamp(opt.Fps,1,30));
        var clock = started ?? Stopwatch.StartNew();
        int previous=0;
        long cap=opt.Limit>0 ? opt.Limit*1000000L : long.MaxValue;
        do
        {
            if(session.Paused)
            {
                clock.Stop();
                while(session.Paused && !finished.Wait(30)) {}
                if(finished.IsCompleted) break;
                clock.Start();
            }
            long start=started!=null && output.Position==0 ? 0 : clock.ElapsedMilliseconds;
            if(opt.Seconds>0 && start>=opt.Seconds*1000L || start>=3600000) break;
            long offset=output.Position;
            using(var frame=grab())
            {
                if(session.WantCover && offset==0)
                {
                    try{session.Cover=Controller.Mini(frame);}
                    catch(Exception ex){Debug.WriteLine(ex);}
                }
                int w=opt.Width>0 ? Math.Min(frame.Width,opt.Width) : frame.Width;
                int h=Math.Max(1,(int)Math.Round(frame.Height*(double)w/frame.Width));
                if(opt.Effects && session.Points.Count<108000)
                {
                    var pt=F.Cursor.Position;
                    int buttons=(Desktop.GetAsyncKeyState(1)<0 ? 1:0)|(Desktop.GetAsyncKeyState(2)<0 ? 2:0);
                    int pressed=buttons & ~previous; previous=buttons;
                    int x=opt.Last.Contains(pt) ? (pt.X-opt.Last.X)*w/frame.Width : -1;
                    int y=x<0 ? -1 : (pt.Y-opt.Last.Y)*h/frame.Height;
                    var last=session.Points.LastOrDefault();
                    if(last==null || x!=last.X || y!=last.Y || last.Button!=0 || pressed!=0)
                        session.Points.Add(new((int)start,x,y,x<0?0:pressed));
                }
                if(w==frame.Width) gif.Add(frame,start);
                else { using var small=new Bitmap(frame,w,h); gif.Add(small,start); }
            }
            if(output.Position+1>cap)
            {
                if(offset==0) throw new IOException(L.T("第一格已超出容量，請降低寬度或提高上限。"));
                output.SetLength(offset); output.Position=offset; output.WriteByte(59);
                session.Limited=true;session.Elapsed=start;return;
            }
            session.Bytes=output.Position;
            progress.Report(clock.Elapsed);
            if(finished.Wait((int)Math.Max(0,interval-(clock.ElapsedMilliseconds-start)))) break;
        } while(!finished.IsCompleted);
        if(finished.IsCompleted && !finished.GetAwaiter().GetResult())
        {
            if(session.Bar!=null && session.Bytes>0)gif.Finish(clock.ElapsedMilliseconds);
            throw new OperationCanceledException();
        }
        session.Elapsed=clock.ElapsedMilliseconds;gif.Finish(session.Elapsed);
    }

    public static async Task<string?> Run(Preferences p, Mode mode, Rectangle area, string app, RecordingState state,bool precise, Func<Rectangle,bool,Bitmap> grab)
    {
        if(area.Width<8 || area.Height<8) throw new ArgumentException(L.T("請選取更大的錄製範圍。"));
        var opt=p.Recording with { Last=area };
        // Capture only after the user starts recording. Keep the first frame off the
        // control-window and file creation paths, then transfer ownership to Record.
        var clock=precise?null:Stopwatch.StartNew();
        Bitmap? first=precise?null:grab(area,opt.Cursor);
        Bitmap Next()
        {
            if(first==null) return grab(area,opt.Cursor);
            var frame=first; first=null; return frame;
        }
        try
        {
            using var outline=new CaptureOutline(area);
            MonitorBar? bar=null;
            bar=new MonitorBar(area,L.T("停止儲存"),paused=>
            {
                state.Paused=paused;
                outline.Paint(paused?Color.DarkOrange:Color.Crimson);
                bar!.Message=paused?L.T("Ⅱ  已暫停"):"● REC";
            });
            try
            {
                state.Bar=bar;
                bar.Message="● REC   00:00.0";
                bar.Show();
                for(int i=precise?opt.Countdown:0;i>0;i--)
                {
                    bar.Message=L.F("{0} 秒後錄製   {1} × {2}", i, area.Width, area.Height);
                    if(await Task.WhenAny(Task.Delay(1000),bar.Finished)==bar.Finished) return null;
                }
                if(bar.Finished.IsCompleted) return null;
                outline.Paint(state.Paused?Color.DarkOrange:Color.Crimson);
                Desktop.DwmFlush();
                var progress=new Progress<TimeSpan>(t=>
                {
                    if(!state.Paused)
                    {
                        bool near=opt.Limit>0 && state.Bytes>=opt.Limit*900000L;
                        string prefix=near?L.T("容量將滿"):t.Milliseconds<650?"● REC":"○ REC";
                        bar.Message=$@"{prefix}  {t:mm\:ss\.f}   {state.Bytes/1000000.0:0.0} MB";
                    }
                });
                string saved=await Task.Run(()=> Storage.Export(p,app,mode,"gif",dst=>
                    Record(dst,Next,bar.Finished,progress,opt,state,clock),state.Preserve));
                outline.Paint(Color.LimeGreen); await Task.Delay(140);
                return saved;
            }
            catch(OperationCanceledException){ return null; }
            finally { state.Bar=null; bar.Finish(false); }
        }
        finally { first?.Dispose(); }
    }
}
