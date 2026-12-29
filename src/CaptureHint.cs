using System.Drawing;
using System.Windows.Forms;
using static PixelGrab.PixelOverlay;

namespace PixelGrab;

internal sealed partial class Selection
{
    readonly Font capFont=new("Microsoft JhengHei UI",9.5f,FontStyle.Bold);
    readonly Dictionary<string,int> capWidths=[];
    const TextFormatFlags HintFlags=TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine;
    static int Measure(string text,Font font)=>TextRenderer.MeasureText(text,font,Size.Empty,HintFlags).Width;
    int CapWidth(string text)
    {
        if(text.Length==0)return 0;
        if(!capWidths.TryGetValue(text,out int w))capWidths[text]=w=Measure(text,capFont)+13;
        return w;
    }
    internal static Rectangle HintPosition(Point pointer,Rectangle limits,Rectangle area,int width,int height)
    {
        width=Math.Min(width,limits.Width);
        height=Math.Min(height,limits.Height);
        int x=pointer.X+17;
        if(x+width>limits.Right)x=pointer.X-width-17;
        x=Compat.Clamp(x,limits.Left,limits.Right-width);
        int below=pointer.Y+20,above=pointer.Y-height-17;
        bool up=!area.IsEmpty && pointer.Y<area.Top+area.Height/2;
        int y=(up && above>=limits.Top || below+height>limits.Bottom)?above:below;
        var result=new Rectangle(x,Compat.Clamp(y,limits.Top,limits.Bottom-height),width,height);
        if(area.IntersectsWith(result))
        {
            if(area.Right+9+width<=limits.Right)result.X=area.Right+9;
            else if(area.Left-9-width>=limits.Left)result.X=area.Left-9-width;
            else if(area.Top-9-height>=limits.Top)result.Y=area.Top-9-height;
            else if(area.Bottom+9+height<=limits.Bottom)result.Y=area.Bottom+9;
        }
        return result;
    }
    internal Rectangle PaintHint(Graphics g,Rectangle limits)
    {
        var skin=UI.Skin;
        Color chip=Highlight,ink=Rgb(skin.OnPrimary);
        string title=Preferences.Label(mode);
        string k1="Esc",s1=L.T("取消"),k2="",s2="",k3="",s3="";
        bool idleRegion=mode==Mode.Region && !adjusting && !drawing;
        bool dimensions=box.Width>0 && box.Height>0;
        string size=dimensions?$"{box.Width} × {box.Height} px":"";
        if(mode==Mode.Region && !adjusting)
        {
            if(drawing)
            {
                title=dimensions?size:L.T("框選中");
                if(ctrlReady && Held(17)){k1="Ctrl";s1=L.T("放開滑鼠，開始編輯");}
                else if(altReady && Held(18)){k1="Alt";s1=L.T("放開滑鼠，釘到桌面");}
                else if(spaceBound && Held(32)){k1="Space";s1=L.T("放開空白鍵，繼續框選");}
                else
                {
                    k1=spaceBound?"Space":"";s1=spaceBound?L.T("移動選框"):"";
                    k2="Ctrl";s2=L.T("編輯");k3="Alt";s3=L.T("釘選");
                }
            }
            else
            {
                title=L.T("拖曳截圖");
                k2="Alt";s2=moreHints?L.T("收合 ▴"):L.T("更多 ▾");
            }
        }
        else if(mode==Mode.Color)
        {
            var c=frozen.GetPixel(mouse.X,mouse.Y);
            title=$"#{c.R:X2}{c.G:X2}{c.B:X2}";
            chip=c;ink=c.GetBrightness()>.57?Color.Black:Color.White;
            k1="";s1=$"RGB {c.R}, {c.G}, {c.B}";k2="Shift";s2=Samples.Count==0?L.T("連續取色"):L.F("已取 {0} 色", Samples.Count);
        }
        else
        {
            title=dimensions?size:mode switch {
                Mode.Window=>L.T("點選視窗"),Mode.Ocr=>L.T("框選要辨識的文字"),Mode.Free=>L.T("圈選截圖範圍"),
                Mode.Scroll=>L.T("框選捲動範圍"),Mode.Mark=>L.T("框選後標註"),Mode.Gif=>"GIF",_=>title};
            if(mode==Mode.Gif && !precise){k2=k1;s2=s1;k1="GIF";s1=drawing?L.T("放開滑鼠，開始錄製"):L.T("拖曳選擇錄製範圍");}
            else if(dimensions)
            {
                k2=k1;s2=s1;k1="";
                s1=mode switch {Mode.Window=>L.T("點一下截圖"),Mode.Ocr=>L.T("放開辨識文字"),Mode.Mark=>L.T("放開開始標註"),
                    Mode.Scroll=>L.T("放開開始捲動截圖"),Mode.Gif=>L.T("調整錄製範圍"),_=>L.T("調整截圖範圍")};
            }
        }
        int Length(string text)=>text.Length==0?0:Measure(text,capFont);
        int len1=Length(s1),len2=Length(s2),len3=Length(s3);
        int Group(string key,int len)=>len==0?0:CapWidth(key)+(key.Length>0?5:0)+len+12;
        int lead=Measure(title,label)+20;
        int width=lead+15+Group(k1,len1)+Group(k2,len2)+Group(k3,len3);
        int homeLength=homeBound && !drawing && !idleRegion ? Length("PixelGrab") : 0;
        int homeWidth=Group("Home",homeLength);
        bool showHome=homeLength>0 && width+homeWidth<=limits.Width;
        if(showHome)width+=homeWidth;
        int height=Math.Max(38,label.Height+19);
        List<(string key,string text,int len,int left,int row)>? extra=null;
        int rows=0;
        if(idleRegion && moreHints)
        {
            extra=new(4);
            int left=10;
            void Add(string key,string text)
            {
                if(key.Length==0)return;
                int len=Length(text),span=Group(key,len);
                if(left!=10 && (extra.Count%2==0 || left+span>limits.Width))left=10;
                if(left==10)rows++;
                extra.Add((key,text,len,left,rows));
                left+=span;
                width=Math.Max(width,left);
            }
            Add(ScreenShortcut,L.T("截此螢幕"));
            Add(L.T("中鍵"),L.T("截視窗"));
            if(repeatBound)Add("R",L.T("重截上次範圍"));
            if(homeBound)Add("Home","PixelGrab");
        }
        int total=height+rows*(height-4);
        var plate=HintPosition(mouse,limits,box,width,total);
        int x=plate.Left,y=plate.Top;
        var state=g.Save();g.SetClip(plate,System.Drawing.Drawing2D.CombineMode.Intersect);
        using var outline=new SolidBrush(Line);
        using var paper=new SolidBrush(Header);
        using var accent=new SolidBrush(chip);
        using var keyFill=new SolidBrush(Rgb(skin.ButtonFace));
        void PixelBox(Brush fill,int left,int top,int w,int h,int cut)
        {
            g.FillRectangle(fill,left+cut,top,w-cut*2,h);
            g.FillRectangle(fill,left,top+cut,w,h-cut*2);
        }
        PixelBox(outline,x,y,width,total,4);
        PixelBox(paper,x+2,y+2,width-4,total-6,3);
        PixelBox(accent,x+5,y+5,lead,height-12,2);
        void Text(string value,Font font,int left,int w,Color color)
            =>TextRenderer.DrawText(g,value,font,new Rectangle(left,y,w,height-3),color,
                HintFlags|TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.PreserveGraphicsClipping);
        Text(title,label,x+5,lead,ink);
        x+=lead+15;
        void KeyHint(string key,string text,int len)
        {
            if(text.Length==0)return;
            int w=CapWidth(key);
            if(w>0)
            {
                PixelBox(outline,x,y+5,w,height-11,2);
                PixelBox(keyFill,x+1,y+6,w-2,height-14,2);
                Text(key,capFont,x,w,Rgb(skin.Text));x+=w+5;
            }
            Text(text,capFont,x,len,Title);x+=len+12;
        }
        KeyHint(k1,s1,len1);KeyHint(k2,s2,len2);KeyHint(k3,s3,len3);
        if(showHome)KeyHint("Home","PixelGrab",homeLength);
        if(extra!=null)
        {
            g.FillRectangle(outline,plate.Left+7,plate.Top+height-4,width-14,1);
            foreach(var item in extra)
            {
                x=plate.Left+item.left;
                y=plate.Top+item.row*(height-4);
                KeyHint(item.key,item.text,item.len);
            }
        }
        g.Restore(state);
        if(magnify)Magnify(g,limits,plate);
        return plate;
    }
}
