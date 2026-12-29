using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Point = System.Drawing.Point;
using Mark = PixelGrab.EditorDocument.Mark;

namespace PixelGrab;

internal sealed partial class Editor
{
    readonly Random dice=new();
    bool partyMode;
    PartyKind partyKind;
    Border ribbon=null!;
    UniformGrid ordinary=null!,festival=null!;
    ContentControl? catHead;
    WrapPanel partyOptions=null!;
    ComboBox? partyVariants;
    TextBox? partySign;
    Button? flipCat;
    Button[] partyButtons=[];
    TextBlock partySize=null!;
    readonly int[] partySizes=[4,48,110,48,104,140];
    readonly int[] variants=new int[6];
    int density=2,seed;
    bool mirror;
    Point? eyeAnchor;
    DispatcherTimer? warpTimer;
    D.Bitmap? warpPreview;
    System.Windows.Media.Imaging.WriteableBitmap? warpView;
    int painted;
    readonly Image ghostEyes=new(){IsHitTestVisible=false,Stretch=Stretch.Fill};
    internal bool PartyMode=>partyMode;
    int PartyVariant {get=>variants[(int)partyKind];set=>variants[(int)partyKind]=value;}
    int PartySize=>partySizes[(int)partyKind];

    void InitParty(Border bar,UniformGrid normal)
    {
        ribbon=bar;ordinary=normal;
        var exit=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(350)};
        var bounce=new DispatcherTimer();
        bool found=false;
        long last=0;
        int clicks=0;
        void Schedule()=>bounce.Interval=TimeSpan.FromSeconds(dice.Next(45,121)*(found?3:1));
        bounce.Tick+=(_,_)=>{
            Schedule();
            if(partyMode || !IsActive || Typing || points.Count!=0 || Mouse.LeftButton!=MouseButtonState.Released ||
                !SystemParameters.ClientAreaAnimation || catHead==null)return;
            var jump=new DoubleAnimation(0,-4,TimeSpan.FromMilliseconds(135)){AutoReverse=true,RepeatBehavior=new RepeatBehavior(2),FillBehavior=FillBehavior.Stop};
            ((TranslateTransform)catHead.RenderTransform).BeginAnimation(TranslateTransform.YProperty,jump);
        };
        exit.Tick+=(_,_)=>{exit.Stop();clicks=0;if(partyMode && points.Count==0)ToggleParty(false);};
        Loaded+=(_,_)=>{
            if(catHead!=null || Template.FindName("CaptionCat",this) is not ContentControl cat)return;
            catHead=cat;
            System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(cat,true);
            cat.RenderTransform=new TranslateTransform();
            cat.Cursor=Cursors.Hand;
            cat.ApplyTemplate();
            cat.ToolTip="…?";
            if(cat.Template.FindName("Eyes",cat) is FrameworkElement eye && eye.Parent is Canvas head)
                head.Background=Brushes.Transparent;
            cat.MouseMove+=(_,e)=>{
                if(!partyMode && cat.Template.FindName("Eyes",cat) is FrameworkElement eyes){
                    var p=e.GetPosition(cat);
                    eyes.RenderTransform=new TranslateTransform((p.X-12)/9,(p.Y-12)/10);
                }
            };
            cat.MouseLeave+=(_,_)=>{if(cat.Template.FindName("Eyes",cat) is FrameworkElement eyes)eyes.RenderTransform=null;};
            cat.PreviewMouseLeftButtonDown+=(_,e)=>{
                e.Handled=true;
                if(points.Count!=0)return;
                exit.Stop();found=true;
                long now=Compat.Milliseconds;
                clicks=now-last<350?clicks+1:1;last=now;
                if(!partyMode){ToggleParty(true);clicks=0;return;}
                if(clicks>=5){clicks=0;Stampede();return;}
                exit.Start();
            };
            Schedule();bounce.Start();
        };
        Closed+=(_,_)=>{exit.Stop();bounce.Stop();StopWarp();};
    }
    internal void ToggleParty(bool enter)
    {
        if(partyMode==enter)return;
        FinishText();CancelGesture();
        if(enter && festival==null)BuildParty();
        partyMode=enter;
        ribbon.Child=enter?festival:ordinary;
        if(catHead!=null){
            foreach(string part in new[]{"Shades","Glint"})
                if(catHead.Template.FindName(part,catHead) is FrameworkElement shape)shape.Visibility=When(enter);
            catHead.ToolTip=enter?L.T("恢復理智"):"…?";
        }
        Title=enter?"PixelGrab    /    "+L.T("瘋狂派對模式"):normalTitle;
        Select(null);
        image.Focus();
    }
    string normalTitle="";
    static string[] Choices(PartyKind kind)=>kind switch{
        PartyKind.Brush=>["花朵","愛心","星星","彩虹","貓腳印","鈔票"],
        PartyKind.Warp=>["推拉","膨脹","收縮","漩渦"],
        PartyKind.Eyes=>["呆滯","鄙視","驚恐","水汪汪","死魚眼","雷射眼"],
        PartyKind.Cat=>["探頭貓","指指貓","睡覺貓","大笑貓","酒醉貓","舉牌貓","施工貓","升天貓"],
        PartyKind.Drama=>["震驚","聖光","冒火","暴怒","皇冠","往生","戀愛","頭目"],
        _=>[]
    };
    void BuildParty()
    {
        normalTitle=Title;
        festival=new UniformGrid{Rows=1,Columns=8}.Space(8,6,8,6);
        festival.Children.Add(EditorIcons.Button(L.T("選取"),()=>Select(null),vertical:true));
        string[] names=["酒醉","歡樂筆","變形","眼睛","放貓","特效","再瘋一點"];
        string[] icons=["🍺","🌼","🌀","👀","🐱","💥","🎲"];
        partyButtons=new Button[7];
        for(int i=0;i<7;i++){
            int index=i;
            string caption=L.T(names[i]);
            var button=UI.Btn(caption,()=>{if(index==6)RandomParty();else ChooseParty((PartyKind)index);},tip:caption);
            var panel=new StackPanel();
            panel.Children.Add(new TextBlock{Text=icons[i],FontFamily=new FontFamily("Segoe UI Emoji"),FontSize=20,HorizontalAlignment=HorizontalAlignment.Center});
            panel.Children.Add(new TextBlock{Text=caption,FontSize=12,HorizontalAlignment=HorizontalAlignment.Center});
            button.Content=panel;button.Padding=new Thickness(1,2,1,2);
            System.Windows.Automation.AutomationProperties.SetName(button,caption);
            festival.Children.Add(button);partyButtons[i]=button;
        }
        partyOptions=new WrapPanel{Visibility=Visibility.Collapsed};
        partyOptions.SetBinding(MaxWidthProperty,new System.Windows.Data.Binding("ActualWidth"){Source=options});
        options.Children.Insert(0,partyOptions);
        flipCat=UI.Btn(L.T("左右翻轉"),()=>{
            if(doc.GetObject(selected)?.Mark is {Art:{Kind:PartyKind.Cat} art} mark){
                doc.ChangeLabel(selected,mark with {Art=art with {Flip=!art.Flip}});UpdateImage();
            }
        });
        objectActions.Children.Insert(0,flipCat);
        partySign=new TextBox{MaxLength=14,Width=126,VerticalContentAlignment=VerticalAlignment.Center,ToolTip=L.T("輸入文字")};
    }
    void SyncParty()
    {
        if(!partyMode)return;
        UI.SetPrimary((Button)festival.Children[0],pointer);
        for(int i=0;i<partyButtons.Length;i++)UI.SetPrimary(partyButtons[i],!pointer && i==(int)partyKind);
    }
    internal void ChooseParty(PartyKind kind)
    {
        if(!partyMode)ToggleParty(true);
        partyKind=kind;Select(Tool.Party);
        var row=partyOptions.Children;row.Clear();partyVariants=null;
        if(kind!=PartyKind.Drink){
            var choice=new ComboBox{Width=144,ItemsSource=Choices(kind).Select(x=>L.T(x)).ToArray(),SelectedIndex=PartyVariant};
            row.Add(choice);partyVariants=choice;
            choice.SelectionChanged+=(_,_)=>{
                if(choice.SelectedIndex<0)return;
                PartyVariant=choice.SelectedIndex;ClearEyes();RefreshSign();
            };
        }
        if(kind!=PartyKind.Drama){
            row.Add(UI.Btn("−",()=>PartyWheel(-1)));
            partySize=UI.Text("",13).Space(5,0,5,0);partySize.VerticalAlignment=VerticalAlignment.Center;
            row.Add(partySize);row.Add(UI.Btn("+",()=>PartyWheel(1)));SizeCaption();
        }
        if(kind==PartyKind.Drink)row.Add(UI.Btn(L.T("再來一杯"),Drink,true));
        if(kind==PartyKind.Brush){
            var spacing=new ComboBox{Width=110,ItemsSource=new[]{L.T("稀疏"),L.T("適中"),L.T("密集")},SelectedIndex=density-1};
            spacing.SelectionChanged+=(_,_)=>density=spacing.SelectedIndex+1;row.Add(spacing);
        }
        if(kind==PartyKind.Cat){
            var flip=UI.Btn(L.T("左右翻轉"),()=>{},mirror);
            flip.Click+=(_,_)=>{mirror=!mirror;UI.SetPrimary(flip,mirror);};
            row.Add(flip);
            row.Add(UI.Btn(L.T("貓咪暴動"),Stampede));
        }
        row.Add(partySign!);RefreshSign();image.Focus();
    }
    void RefreshSign(){
        partySign!.Visibility=When(partyKind==PartyKind.Cat && PartyVariant==5 || partyKind==PartyKind.Drama && PartyVariant==7);
    }
    void SizeCaption()=>partySize.Text=partyKind==PartyKind.Drink?L.F("醉度 {0}/10",PartySize):PartySize+" px";
    bool PartyWheel(int delta)
    {
        if(!partyMode||pointer||points.Count>0||partyKind==PartyKind.Drama)return false;
        bool drink=partyKind==PartyKind.Drink;
        partySizes[(int)partyKind]=Compat.Clamp(PartySize+Math.Sign(delta)*(drink?1:8),drink?1:12,drink?10:420);
        SizeCaption();
        if(eyeAnchor!=null){
            var p=Mouse.GetPosition(image);
            LookAt(new((int)(p.X/scale),(int)(p.Y/scale)));
        }
        return true;
    }
    string PartyHint()=>partyKind switch{
        PartyKind.Drink=>L.T("滾輪調整醉度，點圖片喝一杯"),
        PartyKind.Brush=>L.T("滾輪調整筆刷大小　·　拖曳繪製"),
        PartyKind.Warp=>L.T("拖曳變形，滾輪調整範圍"),
        PartyKind.Eyes=>eyeAnchor==null?L.T("點一下放一顆眼睛，再點一下固定視線"):L.T("移動滑鼠，再點一下固定視線"),
        PartyKind.Cat=>L.T("點一下放貓，選取後可移動或縮放"),
        _=>L.T("拖曳框選特效範圍")
    };

    Mark Sticker(PartyArt art,Point center,int size)
    {
        int w=Math.Min(bitmap.Width,size);
        int h=Math.Min(bitmap.Height,Math.Max(1,art.Kind==PartyKind.Drama && art.Variant==7?w/2:w));
        int x=Compat.Clamp(center.X-w/2,0,bitmap.Width-w),y=Compat.Clamp(center.Y-h/2,0,bitmap.Height-h);
        return new(Tool.Party,[new(x,y),new(x+w,y+h)],D.Color.Empty,size,Art:art);
    }
    PartyArt StyleForParty()=>new(partyKind,PartyVariant,seed,Flip:partyKind==PartyKind.Cat && mirror,
        Sign:partySign?.Text??"",Density:density);
    void Drink(){
        doc.Add(new(Tool.Party,[Point.Empty],D.Color.Empty,PartySize,Art:new(PartyKind.Drink,0,dice.Next())));
        UpdateImage();
    }
    Mark SingleEye(Point p)
    {
        var center=eyeAnchor!.Value;
        double dx=p.X-center.X,dy=p.Y-center.Y,d=Math.Max(PartySize*.45,Math.Sqrt(dx*dx+dy*dy));
        return Sticker(StyleForParty() with {GazeX=(int)(10*dx/d),GazeY=(int)(14*dy/d)},center,PartySize);
    }
    void LookAt(Point p)
    {
        var mark=SingleEye(p);
        var r=Selection.Between(mark.Path[0],mark.Path[1]);
        using var sprite=new D.Bitmap(r.Width,r.Height);
        mark.Art!.Paint(sprite,[Point.Empty,new(r.Width,r.Height)],PartySize);
        ghostEyes.Source=Images.Source(sprite);
        ghostEyes.Width=r.Width*scale;ghostEyes.Height=r.Height*scale;
        Canvas.SetLeft(ghostEyes,r.X*scale);Canvas.SetTop(ghostEyes,r.Y*scale);
    }
    void ClearEyes()
    {
        if(eyeAnchor==null)return;
        eyeAnchor=null;overlay.Children.Remove(ghostEyes);ghostEyes.Source=null;
        LayoutImage();
    }
    void BeginParty(Point start)
    {
        seed=dice.Next();
        if(partyKind==PartyKind.Drink){Drink();return;}
        if(partyKind==PartyKind.Eyes){
            if(eyeAnchor==null){
                eyeAnchor=start;overlay.Children.Add(ghostEyes);LookAt(start);LayoutImage();return;
            }
            doc.Add(SingleEye(start));ClearEyes();UpdateImage();return;
        }
        if(partyKind==PartyKind.Cat){
            selected=doc.Add(Sticker(StyleForParty(),start,PartySize));UpdateImage();return;
        }
        selected=-1;points.Add(start);
        if(partyKind==PartyKind.Warp && PartyVariant!=0){
            warpTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(130)};
            warpTimer.Tick+=(_,_)=>{
                if(points.Count==0 || points.Count>=30){warpTimer?.Stop();return;}
                DragParty(points[points.Count-1]);
            };
            warpTimer.Start();
        }
    }
    void StopWarp(){
        warpTimer?.Stop();warpTimer=null;
        warpPreview?.Dispose();warpPreview=null;warpView=null;painted=0;
    }
    void PreviewWarp()
    {
        if(warpPreview==null){
            warpPreview=(D.Bitmap)bitmap.Clone();
            warpView=new System.Windows.Media.Imaging.WriteableBitmap((System.Windows.Media.Imaging.BitmapSource)image.Source);
            image.Source=warpView;
        }
        // Apply only new samples. Include the preceding point to anchor a push.
        var samples=points.GetRange(Math.Max(0,painted-1),points.Count-Math.Max(0,painted-1)).ToArray();
        StyleForParty().Warp(warpPreview,samples,PartySize,painted!=0);
        painted=points.Count;
        int r=PartySize/2;
        var dirty=D.Rectangle.FromLTRB(samples.Min(p=>p.X)-r,samples.Min(p=>p.Y)-r,
            samples.Max(p=>p.X)+r,samples.Max(p=>p.Y)+r);
        dirty.Intersect(new D.Rectangle(Point.Empty,bitmap.Size));
        if(dirty.Width<=0||dirty.Height<=0)return;
        var bits=warpPreview.LockBits(dirty,D.Imaging.ImageLockMode.ReadOnly,D.Imaging.PixelFormat.Format32bppArgb);
        try{
            warpView!.WritePixels(new Int32Rect(dirty.X,dirty.Y,dirty.Width,dirty.Height),
                bits.Scan0,bits.Stride*(dirty.Height-1)+dirty.Width*4,bits.Stride);
        } finally {warpPreview.UnlockBits(bits);}
    }
    Mark PartyStroke()=>new(Tool.Party,[..points],D.Color.Empty,PartySize,Art:StyleForParty());
    void DragParty(Point pt)
    {
        if(partyKind==PartyKind.Drama){ShowGuide(Selection.Between(points[0],pt));return;}
        var last=points[points.Count-1];
        if(partyKind==PartyKind.Warp && pt!=last){
            if(Math.Abs(pt.X-last.X)+Math.Abs(pt.Y-last.Y)<PartySize/7)return;
            int n=Math.Max(1,Math.Max(Math.Abs(last.X-pt.X),Math.Abs(last.Y-pt.Y))/Math.Max(3,PartySize/6));
            for(int i=1;i<n;i++)points.Add(new(last.X+(pt.X-last.X)*i/n,last.Y+(pt.Y-last.Y)*i/n));
        }
        points.Add(pt);
        long now=Compat.Milliseconds;
        if(now-lastPaint<45)return;
        lastPaint=now;
        if(partyKind==PartyKind.Warp){PreviewWarp();return;}
        using var preview=doc.Preview(PartyStroke());
        image.Source=Images.Source(preview);
    }
    void EndParty(Point end)
    {
        StopWarp();
        if(partyKind==PartyKind.Warp && PartyVariant==0 && points.Count==1)return;
        if(partyKind==PartyKind.Drama && Selection.Between(points[0],end) is var r && (r.Width<5||r.Height<5))
            doc.Add(Sticker(StyleForParty(),end,PartySize));
        else doc.Add(PartyStroke());
    }
    Point RandomPoint()=>new(dice.Next(bitmap.Width),dice.Next(bitmap.Height));
    internal void RandomParty()
    {
        Select(null);
        var group=new List<Mark>();
        switch(dice.Next(5)){
            case 0:
                group.Add(new(Tool.Party,[Point.Empty],D.Color.Empty,dice.Next(2,7),Art:new(PartyKind.Drink,0,dice.Next())));break;
            case 1:
                int w=bitmap.Width-1,h=bitmap.Height-1;
                group.Add(new(Tool.Party,[new(0,0),new(w,0),new(w,h),new(0,h),new(0,0)],D.Color.Empty,44,
                    Art:new(PartyKind.Brush,dice.Next(3),dice.Next())));break;
            default:
                var kind=(PartyKind)dice.Next(3,6);
                group.Add(Sticker(new(kind,dice.Next(Choices(kind).Length),dice.Next()),RandomPoint(),dice.Next(80,180)));break;
        }
        doc.AddGroup(group.ToArray());UpdateImage();
    }
    internal void Stampede()
    {
        Select(null);
        int size=Compat.Clamp(Math.Min(bitmap.Width/5,bitmap.Height/3),20,144);
        var cats=Enumerable.Range(0,8).Select(i=>Sticker(new(PartyKind.Cat,i,dice.Next(),Flip:i%2==1,Sign:"!"),
            new((2*(i%4)+1)*bitmap.Width/8+dice.Next(-size/4,size/4),(i/4*2+1)*bitmap.Height/4+dice.Next(-size/3,size/3)),size)).ToArray();
        doc.AddGroup(cats);
        if(!SystemParameters.ClientAreaAnimation || !IsVisible || canvas.Width<10){UpdateImage();return;}
        // Only animate the eight small sprites. The document already contains the final group.
        var layer=new Canvas{IsHitTestVisible=false,ClipToBounds=true,Width=canvas.Width,Height=canvas.Height};
        overlay.Children.Add(layer);
        var revision=doc.Revision;
        for(int i=0;i<cats.Length;i++){
            var cat=cats[i];var area=Selection.Between(cat.Path[0],cat.Path[1]);
            using var tile=new D.Bitmap(100,100);
            cat.Art!.Paint(tile,[new(0,0),new(100,100)],100);
            var spin=new RotateTransform();
            var sprite=new Image{Source=Images.Source(tile),Width=area.Width*scale,Height=area.Height*scale,
                RenderTransformOrigin=new(.5,.5),RenderTransform=spin};
            layer.Children.Add(sprite);
            double x=area.Left*scale,y=area.Top*scale;
            double sx=i%4==0?-sprite.Width:i%4==1?canvas.Width:x;
            double sy=i%4==2?-sprite.Height:i%4==3?canvas.Height:y;
            int ms=580+40*i;
            DoubleAnimationUsingKeyFrames Fly(double from,double to,double impact){
                var a=new DoubleAnimationUsingKeyFrames();
                a.KeyFrames.Add(new LinearDoubleKeyFrame(from,TimeSpan.Zero));
                a.KeyFrames.Add(new LinearDoubleKeyFrame(impact,TimeSpan.FromMilliseconds(ms*.56)));
                a.KeyFrames.Add(new LinearDoubleKeyFrame(to+(to-impact)*.15,TimeSpan.FromMilliseconds(ms*.78)));
                a.KeyFrames.Add(new LinearDoubleKeyFrame(to,TimeSpan.FromMilliseconds(ms)));return a;
            }
            sprite.BeginAnimation(Canvas.LeftProperty,Fly(sx,x,sx==x?x:sx<0?canvas.Width-sprite.Width:0));
            var fall=Fly(sy,y,sy==y?Math.Max(0,y-30):sy<0?canvas.Height-sprite.Height:0);
            if(i==cats.Length-1)fall.Completed+=(_,_)=>{
                overlay.Children.Remove(layer);
                if(IsVisible && doc.Revision==revision && points.Count==0)UpdateImage();
            };
            sprite.BeginAnimation(Canvas.TopProperty,fall);
            spin.BeginAnimation(RotateTransform.AngleProperty,Fly(0,0,i%2==0?86:-86));
        }
    }
}
