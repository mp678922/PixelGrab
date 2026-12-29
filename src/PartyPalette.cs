using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Point=System.Drawing.Point;
using Mark=PixelGrab.EditorDocument.Mark;
using Edit=PixelGrab.EditorDocument.Edit;

namespace PixelGrab;

internal sealed partial class Editor
{
    readonly Dictionary<(PartyKind,int),BitmapSource> thumbnails=[];
    readonly List<Button> variantButtons=[];
    static Canvas BroomIcon()
    {
        var icon=new Canvas{Width=28,Height=24,HorizontalAlignment=HorizontalAlignment.Center,IsHitTestVisible=false};
        RenderOptions.SetEdgeMode(icon,EdgeMode.Aliased);
        void Layer(string color,string pixels)=>icon.Children.Add(new System.Windows.Shapes.Path{
            Data=Geometry.Parse(pixels),Fill=UI.Brush(color)});
        // Stepped silhouette, wrapped ferrule and a fan of straw.
        Layer("#352344","M22 1H25V2H26V5L17 14V18H16V21H14V23H6V22H3V20H1V18H4V16H6V13H8V11H10V9H14Z");
        Layer("#DA814D","M23 3H24V5L16 13L14 11Z");
        Layer("#FFCE65","M9 13L15 17V20H13V21H7V20H4L8 16Z");
        Layer("#FFF2AC","M9 14L11 15L7 19H5ZM12 17H14L12 21H10Z");
        Layer("#D97637","M10 17H11L9 21H7ZM14 18H15V20H13Z");
        Layer("#39CFAC","M11 11H14L16 13V16L10 12Z");
        Layer("#ED4978","M5 2H7V4H9V6H7V8H5V6H3V4H5ZM22 18H25V20H22Z");
        Layer("#397DB3","M20 12H22V15H20ZM1 11H4V13H1Z");
        Layer("#FFAD27","M25 10H27V12H25ZM18 21H20V23H18Z");
        return icon;
    }
    int editSticker=-1;
    int Cups=>doc.Recipe.OfType<Mark>().LastOrDefault(m=>m.Art?.Kind==PartyKind.Drink)?.Width/2??0;
    static Button Small(string glyph,string title,Action click)
    {
        var b=UI.Btn(glyph,click,tip:title);
        b.Width=34;b.Height=34;b.Margin=new Thickness(1);b.Padding=new Thickness(1);
        b.FontSize=17;b.FontFamily=new FontFamily("Segoe UI Emoji, Segoe UI Symbol");
        System.Windows.Automation.AutomationProperties.SetName(b,title);
        ToolTipService.SetInitialShowDelay(b,160);
        return b;
    }
    static BitmapSource Tile(PartyArt art,int side=64,bool thumbnail=false)
    {
        using var bmp=new D.Bitmap(side,side);
        if(thumbnail && art.Kind==PartyKind.Drama && art.Variant==7)
            art.Paint(bmp,[new(0,side/4),new(side,side*3/4)],side);
        else if(thumbnail && art.Kind==PartyKind.Brush && art.Variant==5){
            using var g=D.Graphics.FromImage(bmp);
            PartySprites.Draw(g,PartySprites.Bills,0,0,side,side);
        }
        else if(art.Kind==PartyKind.Brush)art.Paint(bmp,[new(side/2,side/2)],side);
        else art.Paint(bmp,[new(0,0),new(side,side)],side);
        return Images.Source(bmp);
    }
    string CupLabel(int n)=>n switch{
        1=>L.T("微醺"),2=>L.T("有點意思"),3=>L.T("開始茫了"),4=>L.T("你有兩個頭"),5=>L.T("誰幫我叫車"),_=>L.T("清醒")};
    void BuildChoices()
    {
        var row=partyOptions.Children;
        row.Clear();variantButtons.Clear();
        var strip=new StackPanel{Orientation=Orientation.Horizontal};
        var list=new ScrollViewer{Content=strip,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled,HorizontalScrollBarVisibility=ScrollBarVisibility.Hidden,Focusable=false};
        list.PreviewMouseWheel+=(_,e)=>{if(list.ScrollableWidth>0){list.ScrollToHorizontalOffset(list.HorizontalOffset-Math.Sign(e.Delta)*72);e.Handled=true;}};
        var prev=Small("‹",L.T("上一組"),()=>list.ScrollToHorizontalOffset(list.HorizontalOffset-108));
        var next=Small("›",L.T("下一組"),()=>list.ScrollToHorizontalOffset(list.HorizontalOffset+108));
        prev.Width=next.Width=22;prev.Visibility=next.Visibility=Visibility.Collapsed;
        row.Add(prev);row.Add(list);row.Add(next);
        string[] labels=partyKind==PartyKind.Drink?Enumerable.Range(1,5).Select(CupLabel).ToArray():Choices(partyKind).Select(x=>L.T(x)).ToArray();
        for(int i=0;i<labels.Length;i++){
            int index=i;
            var b=Small("🍺",labels[i],()=>PickVariant(index));
            if(partyKind==PartyKind.Drink){
                b.MouseEnter+=(_,_)=>PreviewCups(index+1);
                b.MouseLeave+=(_,_)=>HideGhost();
            }else if(partyKind==PartyKind.Warp){
                b.Content=new[]{"↝","⤢","⤡","🌀"}[i];
            }else{
                if(!thumbnails.TryGetValue((partyKind,i),out var icon)){
                    icon=Tile(new(partyKind,i,37),thumbnail:true);thumbnails[(partyKind,i)]=icon;
                }
                b.Content=new Image{Source=icon,Width=27,Height=27};
            }
            strip.Children.Add(b);variantButtons.Add(b);
        }
        partySize=UI.Text("",13).Space(4,0,4,0);partySize.VerticalAlignment=VerticalAlignment.Center;
        if(partyKind==PartyKind.Drink){
            row.Add(partySize);row.Add(UI.Btn(L.T("再來一杯"),Drink,true));row.Add(UI.Btn(L.T("醒酒"),()=>ResetParty(true)));
        }else if(editSticker<0){
            row.Add(Small("−",L.T("縮小"),()=>PartyWheel(-1)));
            row.Add(partySize);partySize.Text=PartySize+" px";
            row.Add(Small("+",L.T("放大"),()=>PartyWheel(1)));
        }
        if(partyKind==PartyKind.Brush){
            string[] levels=[L.T("稀疏"),L.T("適中"),L.T("密集")];
            var spacing=UI.Btn(levels[density-1],()=>{},tip:L.T("密度"));
            spacing.Click+=(_,_)=>{density=density%3+1;spacing.Content=levels[density-1];};
            row.Add(spacing);
        }
        if(partyKind==PartyKind.Cat && editSticker<0){
            var flip=Small("↔",L.T("左右翻轉"),()=>{});
            flip.Click+=(_,_)=>{mirror=!mirror;UI.SetPrimary(flip,mirror);HideGhost();};
            UI.SetPrimary(flip,mirror);row.Add(flip);
            row.Add(Small("🎉",L.T("貓咪暴動"),Stampede));
        }
        row.Add(partySign!);RefreshSign();
        if(editSticker>=0)row.Add(Small("✓",L.T("完成"),FinishSticker));
        void Fit(){
            double other=0;
            foreach(FrameworkElement child in row){
                if(child==prev||child==next||child==list||child.Visibility!=Visibility.Visible)continue;
                child.Measure(new Size(double.PositiveInfinity,60));other+=child.DesiredSize.Width;
            }
            double room=Math.Max(100,(options.ActualWidth>0?options.ActualWidth:MinWidth-32)-other-6);
            bool overflow=labels.Length*36>room;
            prev.Visibility=next.Visibility=When(overflow);
            list.Width=Math.Min(labels.Length*36,room-(overflow?48:0));
        }
        list.Loaded+=(_,_)=>Fit();
        partyFit=Fit;Fit();UpdateChoices();
    }
    Action? partyFit;
    void UpdateChoices()
    {
        if(!partyMode)return;
        clearParty!.IsEnabled=doc.Recipe.OfType<Mark>().Any(m=>m.Art!=null);
        for(int i=0;i<variantButtons.Count;i++)
            UI.SetPrimary(variantButtons[i],partyKind==PartyKind.Drink?i<Cups:i==PartyVariant);
        if(partyKind==PartyKind.Drink && partySize!=null)partySize.Text=CupLabel(Cups);
    }
    internal void PickVariant(int index)
    {
        HideGhost();
        if(partyKind==PartyKind.Drink){SetCups(index+1);return;}
        PartyVariant=index;RefreshSign();partyFit?.Invoke();UpdateChoices();
        if(editSticker>=0)ApplyStickerStyle();
        React();image.Focus();
    }
    internal void ResetParty(bool drinksOnly)
    {
        FinishText();Select(null);doc.ClearParty(drinksOnly);
        if(drinksOnly)ChooseParty(PartyKind.Drink);
        UpdateImage();React();
    }
    internal void SetCups(int n)
    {
        HideGhost();n=Compat.Clamp(n,0,5);
        if(n==Cups)return;
        doc.ApplyParty(DrinkRecipe(n));UpdateImage();React();
    }
    Edit[] DrinkRecipe(int n)
    {
        var recipe=doc.Recipe.Where(e=>e is not Mark{Art.Kind:PartyKind.Drink}).ToList();
        if(n>0)recipe.Add(new Mark(Tool.Party,[Point.Empty],D.Color.Empty,n*2,Art:new(PartyKind.Drink,0,37)));
        return recipe.ToArray();
    }
    D.Bitmap? soberPreview;
    object? previewRevision;
    void ReleaseCupPreview()
    {
        soberPreview?.Dispose();soberPreview=null;previewRevision=null;
    }
    void PreviewCups(int n)
    {
        if(pointer||partyKind!=PartyKind.Drink)return;
        HideGhost();
        double ratio=Math.Min(1,900d/Math.Max(bitmap.Width,bitmap.Height));
        if(previewRevision!=doc.Revision || soberPreview==null){
            ReleaseCupPreview();
            using var clean=Cups==0?null:doc.Replay(DrinkRecipe(0));
            soberPreview=Images.Resize(clean??bitmap,new(Math.Max(1,(int)(bitmap.Width*ratio)),Math.Max(1,(int)(bitmap.Height*ratio))));
            previewRevision=doc.Revision;
        }
        using var preview=(D.Bitmap)soberPreview.Clone();
        new PartyArt(PartyKind.Drink,0,37).Paint(preview,[Point.Empty],Math.Max(1,(int)Math.Round(n*2*ratio)));
        Ghost(Images.Source(preview),new(Point.Empty,bitmap.Size),1);
        partySize.Text=CupLabel(n);
    }
    readonly Image ghost=new(){IsHitTestVisible=false,Stretch=Stretch.Fill,Visibility=Visibility.Collapsed};
    (PartyArt,int)? ghostKey;
    Point toneOrigin;
    long toneTime;
    void Ghost(BitmapSource source,D.Rectangle at,double opacity)
    {
        ghost.Opacity=opacity;ghost.Source=source;
        ghost.Width=at.Width*scale;ghost.Height=at.Height*scale;
        Canvas.SetLeft(ghost,at.X*scale);Canvas.SetTop(ghost,at.Y*scale);ghost.Visibility=Visibility.Visible;
    }
    void HideGhost()
    {
        ghost.Visibility=Visibility.Collapsed;ghost.Source=null;ghostKey=null;
        if(partyMode && partyKind==PartyKind.Drink && partySize!=null)partySize.Text=CupLabel(Cups);
        brushEdge.Visibility=brushRing.Visibility=Visibility.Collapsed;
    }
    Point CursorPoint(){var p=Mouse.GetPosition(image);return new((int)(p.X/scale),(int)(p.Y/scale));}
    void HoverParty(Point p)
    {
        if(!partyMode||pointer||points.Count!=0||eyeAnchor!=null||aiming||editSticker>=0)return;
        if(partyKind==PartyKind.Drink)return;
        var art=StyleForParty();
        if(art.Sticker && doc.Pick(p,0)?.Mark.Art?.Sticker==true){HideGhost();image.Cursor=Cursors.SizeAll;return;}
        image.Cursor=Cursors.Cross;
        if(partyKind==PartyKind.Warp){
            double d=PartySize*scale;
            foreach(var ring in new[]{brushEdge,brushRing}){
                ring.Visibility=Visibility.Visible;ring.Width=ring.Height=d;
                Canvas.SetLeft(ring,p.X*scale-d/2);Canvas.SetTop(ring,p.Y*scale-d/2);
            }
            return;
        }
        var mark=Sticker(art,p,PartySize);
        var r=art.Kind==PartyKind.Brush?new D.Rectangle(p.X-PartySize/2,p.Y-PartySize/2,PartySize,PartySize):Selection.Between(mark.Path[0],mark.Path[1]);
        bool drama=art.Kind==PartyKind.Drama;
        long now=Compat.Milliseconds;
        if(ghostKey!=(art,PartySize) || drama && (r.X!=toneOrigin.X || r.Y!=toneOrigin.Y) &&
            (now-toneTime>=24 || Math.Abs(r.X-toneOrigin.X)+Math.Abs(r.Y-toneOrigin.Y)>=8)){
            var display=drama?mark.Adapt(bitmap).Art!:art;
            ghost.Source=Tile(display,art.Kind==PartyKind.Cat?Math.Min(256,PartySize):Compat.Clamp(PartySize,48,256));
            ghostKey=(art,PartySize);toneOrigin=new(r.X,r.Y);toneTime=now;
        }
        Ghost((BitmapSource)ghost.Source,r,drama?1:.72);
    }
}
