using System.Windows;
using System.Windows.Media.Imaging;

namespace PixelGrab;

internal sealed partial class Controller
{
    internal CaptureTip? TipWindow {get;private set;}
    bool wasOpen;
    void ClearTip(){TipWindow?.Close();TipWindow=null;}
    void Push(Tip tip)
    {
        try
        {
            TipWindow??=new CaptureTip(p,()=>Shelf.OpenFromTip());
            TipWindow.Push(tip);
        }
        catch(Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            ClearTip();Notice(tip.Title,tip.Warning);
        }
    }
    internal static BitmapSource Mini(D.Bitmap image)
    {
        double k=Math.Min(1,Math.Min(204.0/image.Width,148.0/image.Height));
        using var mini=new D.Bitmap(image,Math.Max(1,(int)(image.Width*k)),Math.Max(1,(int)(image.Height*k)));
        return Images.Source(mini);
    }
    internal static string Outcome(bool copied,bool remembered,bool saved)=>(copied,remembered,saved) switch
    {
        (true,_,true)=>L.T("已複製並存檔"),
        (true,_,_)=>L.T("已複製截圖"),
        (_,_,true)=>L.T("已儲存圖片"),
        (_,true,_)=>L.T("已加入歷史"),
        _=>L.T("尚未輸出")
    };
    void PhotoTip(D.Bitmap image,D.Rectangle? area,Flow flow,string source,Mode mode,string? path,string? output,List<string> ok,bool failed)
    {
        bool copied=ok.Contains("複製"),saved=ok.Contains("存檔"),kept=ok.Contains("保留");
        string title=Outcome(copied,kept,saved);
        byte[]? data=null;
        if(!failed && output!=null)
        {
            Push(new(Kind.Photo,title,Path.GetFileName(output),area,(L.T("開啟"),()=>UI.OpenResult(output)),
                (L.T("開啟位置"),()=>UI.OpenLocation(output)),p.PrivateTips?null:Mini(image),History:kept,PreviewAction:View,DragFile:output??path,Pin:Pin,Read:Read));return;
        }
        // The captured bitmap belongs to the caller. Retain only a path, or an encoded
        // copy until the card expires if the user disabled history.
        if(path==null && (output==null || failed))
        {
            using var bytes=new MemoryStream();
            image.Save(bytes,D.Imaging.ImageFormat.Png);data=bytes.ToArray();
        }
        D.Bitmap Load()
        {
            if(path!=null)return Storage.Open(path);
            if(data==null)return Storage.Open(output!);
            using var ms=new MemoryStream(data);using var original=new D.Bitmap(ms);
            return new D.Bitmap(original);
        }
        void Pin()
        {
            if(path!=null)
            {
                if(!PinWindow.ContainsFile(path))new PinWindow(path,!trial).Show();
                return;
            }
            using var bmp=Load();
            new PinWindow(Images.Source(bmp),!trial).Show();
        }
        async void Read()
        {
            try { using var bmp=Load();await UI.Ocr(bmp); }
            catch(Exception ex){UI.Error(ex.Message);}
        }
        void View()
        {
            if(path!=null){Shelf.OpenFromTip(Kind.Photo,path);return;}
            if(MessageBox.Show(L.T("這張圖未保留。要將它加入本機最近 10 張並開啟嗎？"),"PixelGrab",
                MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            using var bmp=Load();
            Shelf.OpenFromTip(Kind.Photo,store.Add(bmp,p.MergeCopies));
        }
        void Edit()=>new Editor(Load(),p,store:store,unretained:!kept){VersionSource=path}.ShowForInput();
        void Save()
        {
            using var bmp=Load();
            if(UI.Save(bmp,p) is {} file)Push(new(Kind.Photo,L.T("已另存圖片"),Path.GetFileName(file),area,
                (L.T("開啟"),()=>UI.OpenResult(file)),(L.T("開啟位置"),()=>UI.OpenLocation(file)),History:kept));
        }
        var summary=$"{image.Width} × {image.Height}"+(copied?L.T("  ·  Ctrl + V 貼上"):"");
        if(failed)
        {
            string missing=flow.Copy && !copied?L.T("複製"):flow.Save && !saved?L.T("存檔"):L.T("保留");
            var delivered=new HashSet<string>(ok);
            void Retry()
            {
                using var bmp=Load();
                Output(bmp,mode,source,false,flow with {Review=false,Edit=false,Display=0},delivered,area,path);
            }
            Push(new(Kind.Photo,L.F("{0}，{1}失敗",title,missing),L.T("可只重試失敗項目"),area,
                (L.T("重試"),Retry),(L.T("另存"),Save),Warning:true,History:kept));return;
        }
        Push(new(Kind.Photo,title,summary,area,(L.T("編輯"),Edit),(L.T("另存"),Save),p.PrivateTips?null:Mini(image),History:kept,PreviewAction:View,DragFile:output??path,Pin:Pin,Read:Read));
    }
    void PresentOther(Entry entry,string note,D.Rectangle? area,bool limited=false,RecordingState? recordingState=null)
    {
        int display=p.ResultDisplay;
        bool gif=entry.Kind==Kind.Gif;
        string? text=entry.Kind==Kind.Color?Swatches.Format(D.ColorTranslator.FromHtml(entry.Value),p.ColorFormat):gif?null:entry.Value;
        bool failed=false;
        if(text!=null)
        {
            try { Clipboard.SetText(text);note=entry.Kind==Kind.Color?L.T("已複製色碼"):L.T("已複製辨識文字"); }
            catch(System.Runtime.InteropServices.ExternalException){failed=true;note=L.T("已保留，複製失敗");}
        }
        bool focus=display==2;
        bool update=Shelf.Present(note,gif?entry.Value:null,wasOpen || display is 1 or 2,focus);
        if(focus && update)Shelf.FocusAfterCapture(true,p.For(Mode.Region).ShakeOnFocus);
        if(failed)
        {
            Push(new(entry.Kind,note,L.T("剪貼簿忙碌"),area,(L.T("重試"),()=>Clipboard.SetText(text!)),(L.T("查看"),Shelf.OpenFromTip),Warning:true));return;
        }
        if(display!=0)return;
        if(gif)
        {
            BitmapSource? cover=null;
            string detail="";
            if(!p.PrivateTips)
            {
                try
                {
                    long duration;
                    if(recordingState?.Cover is {} cached){cover=cached;duration=recordingState.Elapsed;}
                    else
                    {
                        using var src=new GifSource(entry.Value);
                        using var frame=src.Frame(0);cover=Mini(frame);duration=src.Duration;
                    }
                    detail=L.F("{0:0.0} 秒  ·  {1:0.00} MB", duration/1000d, new FileInfo(entry.Value).Length/1000000d);
                }
                catch(Exception ex){System.Diagnostics.Debug.WriteLine(ex);}
            }
            Push(new(Kind.Gif,note,detail,area,(L.T("剪輯"),()=>Shelf.EditGif(entry)),(L.T("開啟位置"),()=>UI.OpenLocation(entry.Value)),cover,Warning:limited,PreviewAction:()=>Shelf.OpenFromTip(Kind.Gif,entry.Value),DragFile:entry.Value));
        }
        else if(entry.Kind==Kind.Color)
        {
            var color=D.ColorTranslator.FromHtml(entry.Value);
            Push(new(Kind.Color,note,text!,area,(L.T("複製 RGB"),()=>Clipboard.SetText(Swatches.Format(color,2))),
                (L.T("收藏"),()=>Shelf.SaveColor(entry)),Swatch:UI.Brush(entry.Value)));
        }
        else
        {
            var excerpt=text!.Substring(0,Math.Min(100,text.Length)).Replace('\n',' ').Replace('\r',' ');
            Push(new(Kind.Text,note,excerpt,area,(L.T("查看文字"),Shelf.OpenFromTip),(L.T("再複製"),()=>Clipboard.SetText(text))));
        }
    }
}
