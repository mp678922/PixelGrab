using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Windows.Interop;
using System.Runtime.InteropServices;

namespace PixelGrab;

internal sealed record Tip(Kind Kind,string Title,string Detail,D.Rectangle? Area,
    (string Text,Action Run) First,(string Text,Action Run)? Second=null,
    BitmapSource? Preview=null,Brush? Swatch=null,bool Warning=false,bool History=true,Action? PreviewAction=null,
    string? DragFile=null,Action? Pin=null,Action? Read=null);

internal sealed class CaptureTip:Window
{
    [DllImport("user32.dll")]static extern int GetWindowLong(IntPtr h,int index);
    [DllImport("user32.dll")]static extern int SetWindowLong(IntPtr h,int index,int value);
    readonly DispatcherTimer clock=new(){Interval=TimeSpan.FromMilliseconds(60)};
    readonly System.Diagnostics.Stopwatch elapsed=new();
    readonly Preferences prefs;
    readonly Action history;
    readonly ScaleTransform progress=new();
    int duration;
    double budget;
    bool overButton;
    internal bool Paused=>dragging || overButton || hovering && prefs.PauseTips;
    internal double Remaining=>Math.Max(0,budget-elapsed.Elapsed.TotalMilliseconds);
    internal static double Grace(double remaining)=>Math.Max(2000,remaining);
    void SyncCountdown(bool grace=false)
    {
        if(!IsVisible || shown==null)return;
        if(Paused){elapsed.Stop();clock.Stop();return;}
        if(grace)
        {
            budget=Grace(Remaining);elapsed.Reset();
            progress.ScaleX=budget/duration;
        }
        elapsed.Start();clock.Start();
    }
    Tip? shown,next;
    internal int Count {get;private set;}
    internal Tip? Current=>shown;
    internal Button? PreviewButton {get;private set;}
    internal Button? PrimaryButton {get;private set;}
    internal Button? HistoryButton {get;private set;}
    bool hovering,dragging;
    public CaptureTip(Preferences prefs,Action history)
    {
        this.prefs=prefs;this.history=history;
        Width=348;Height=138;ShowInTaskbar=false;ShowActivated=false;Topmost=true;
        WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
        WindowStartupLocation=WindowStartupLocation.Manual;
        SourceInitialized+=(_,_)=>{
            var h=new WindowInteropHelper(this).Handle;
            SetWindowLong(h,-20,GetWindowLong(h,-20)|0x08000000|0x80);
            Desktop.SetWindowDisplayAffinity(h,0x11);
            Position();
        };
        MouseEnter+=(_,_)=>{hovering=true;SyncCountdown();};
        MouseLeave+=(_,_)=>{
            if(!IsVisible || dragging)return;
            bool extend=Paused;
            hovering=overButton=false;
            if(next is {} pending)Render(pending,false);
            else SyncCountdown(extend);
        };
        clock.Tick+=(_,_)=>{
            progress.ScaleX=Remaining/duration;
            if(progress.ScaleX<=0)Dismiss();
        };
        Closed+=(_,_)=>Reset();
        SizeChanged+=(_,_)=>{if(IsVisible)Position();};
    }
    void Reset()
    {
        clock.Stop();elapsed.Reset();next=shown=null;PreviewButton=PrimaryButton=HistoryButton=null;Content=null;Count=0;hovering=overButton=dragging=false;
    }
    internal void Dismiss(){Hide();Reset();}
    internal void Suspend()
    {
        if(!IsVisible)return;
        hovering=IsMouseOver;Hide();clock.Stop();elapsed.Stop();
    }
    internal void Resume()
    {
        if(shown==null || IsVisible)return;
        hovering=overButton=false;Position();Show();hovering=IsMouseOver;SyncCountdown();
    }
    internal void Push(Tip item)
    {
        bool merge=prefs.GroupTips && !item.Warning && item.Kind==Kind.Photo && shown is {Kind:Kind.Photo,Warning:false};
        Count=merge?Count+1:1;
        if(dragging){next=item;return;}
        if(Paused && shown!=null && !item.Warning)
        {
            next=item;Resume();
            if(IsMouseOver && Paused){SyncCountdown();return;}
        }
        Render(item,!merge);
    }
    void Render(Tip item,bool animate)
    {
        shown=item;next=null;overButton=false;
        var skin=UI.Skin;
        bool privacy=prefs.PrivateTips;
        bool hint=!privacy && item.History && !item.Warning && prefs.TipsSeen<3 && !string.IsNullOrEmpty(prefs.Keys.GetValueOrDefault(Mode.History,""));
        Height=(privacy?108:136)+(hint?22:0);
        var layout=new DockPanel();
        var card=new Border {Child=layout,Background=skin.Paper,BorderBrush=skin.Line,BorderThickness=new Thickness(2,2,3,3)};
        var header=new DockPanel{Background=skin.Header,Height=34};
        Button Key(string label,Action action,bool primary=false)
        {
            var b=UI.Btn(label,()=>{Dismiss();action();},primary);
            b.MouseEnter+=(_,_)=>{if(shown!=item)return;overButton=true;SyncCountdown();};
            b.MouseLeave+=(_,_)=>{if(shown!=item || !IsVisible)return;overButton=false;SyncCountdown(true);};
            b.Focusable=false;b.FontSize=13;b.MinHeight=25;b.Padding=new Thickness(8,2,8,2);b.Margin=new Thickness(2,1,2,1);
            return b;
        }
        var close=Key("×",()=>{});close.Width=30;close.FontSize=15;close.Padding=new Thickness(0);close.Margin=new Thickness(3);
        System.Windows.Automation.AutomationProperties.SetName(close,L.T("關閉通知"));
        UI.Dock(header,close,Dock.Right);
        if(Count>1)UI.Dock(header,UI.Text(L.F("連拍 {0} 張", Count),12,skin.Title,true).Space(4,0,6,0),Dock.Right);
        var brand=HistoryButton=Key("PixelGrab",history);
        brand.Background=brand.BorderBrush=Brushes.Transparent;brand.Foreground=skin.Title;
        brand.Resources["KeyShadow"]=Brushes.Transparent;brand.Resources["KeyDepth"]=new Thickness(0);
        brand.HorizontalContentAlignment=HorizontalAlignment.Left;
        var identity=new StackPanel{Orientation=Orientation.Horizontal};
        var cat=skin.Logo(23);
        var title=UI.Text("PixelGrab",17,skin.Title,true);
        title.FontFamily=new FontFamily("Consolas");
        identity.Children.Add(cat);identity.Children.Add(title.Space(6,0,0,0));
        brand.Content=identity;brand.ToolTip=L.T("開啟歷史小窗");brand.IsHitTestVisible=item.History;
        header.Children.Add(brand);UI.Dock(layout,header,Dock.Top);
        progress.ScaleX=1;
        UI.Dock(layout,new Border {Height=4,Background=item.Warning?skin.Danger:skin.Primary,RenderTransform=progress},Dock.Bottom);
        if(hint)
        {
            UI.Dock(layout,UI.Text(L.T("開啟小窗   ")+prefs.Keys[Mode.History],12,skin.Muted).Space(12,0,0,4),Dock.Bottom);
            prefs.TipsSeen++;
        }
        var body=new DockPanel {Background=Brushes.Transparent,Margin=new Thickness(9,5,8,4)};
        PreviewButton=null;
        if(!privacy && (item.Preview!=null || item.Swatch!=null))
        {
            var cover=PreviewButton=Key("",item.PreviewAction??item.First.Run);
            string label=item.PreviewAction==null?item.First.Text:item.History?L.T("在小窗查看這張圖"):L.T("加入歷史並查看…");
            cover.ToolTip=label+(item.DragFile==null?"":L.T(" · 拖曳分享"))+(item.Pin==null?"":L.T(" · 中鍵釘到桌面"));
            if(item.DragFile is {} path)Shelf.WireDrag(cover,path,active=>{
                dragging=active;
                if(active){clock.Stop();elapsed.Stop();}
                else if(next is {} pending)Render(pending,false);
                else if(IsVisible){hovering=IsMouseOver;overButton=cover.IsMouseOver;SyncCountdown(true);}
            });
            if(item.Pin!=null)cover.PreviewMouseDown+=(_,e)=>{
                if(e.ChangedButton!=System.Windows.Input.MouseButton.Middle)return;
                e.Handled=true;Dismiss();
                try{item.Pin();}catch(Exception ex){UI.Error(ex.Message);}
            };
            cover.Width=102;cover.Padding=new Thickness(2);cover.Margin=new Thickness(0,1,10,1);
            cover.HorizontalContentAlignment=HorizontalAlignment.Stretch;cover.VerticalContentAlignment=VerticalAlignment.Stretch;
            cover.Content=new Border {Background=item.Swatch??new ImageBrush(item.Preview){Stretch=Stretch.Uniform}};
            System.Windows.Automation.AutomationProperties.SetName(cover,label);
            UI.Dock(body,cover,Dock.Left);
        }
        var info=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
        TextBlock Line(string text,int size,Brush color,bool bold)
        {
            var line=UI.Text(text,size,color,bold);line.TextWrapping=TextWrapping.NoWrap;line.TextTrimming=TextTrimming.CharacterEllipsis;
            info.Children.Add(line);return line;
        }
        Line((item.Warning?"!  ":"✓  ")+item.Title,15,item.Warning?skin.Danger:skin.Text,true);
        if(!privacy) Line(item.Detail,13,skin.Muted,false).Margin=new Thickness(0,1,0,3);
        var actions=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(-2,3,0,0)};
        actions.Children.Add(PrimaryButton=Key(item.First.Text,item.First.Run,true));
        if(item.Second is {} second)actions.Children.Add(Key(second.Text,second.Run));
        if(!privacy && item.Pin!=null && item.Read!=null && PreviewButton!=null)
        {
            var (pin,text)=ShelfPanel.ToolArt();
            var tools=new StackPanel{Orientation=Orientation.Horizontal,Visibility=Visibility.Hidden};
            void Quick(Canvas icon,string name,Action go)
            {
                var key=Key("",go);key.Width=27;key.Height=27;key.Padding=new Thickness(2);
                key.Content=new Viewbox{Child=icon,Width=19,Height=19};key.ToolTip=name;
                System.Windows.Automation.AutomationProperties.SetName(key,name);
                tools.Children.Add(key);
            }
            Quick(pin,L.T("釘在桌面"),item.Pin);
            Quick(text,L.T("辨識並複製文字"),item.Read);
            actions.Children.Add(tools);
            body.MouseEnter+=(_,_)=>tools.Visibility=Visibility.Visible;

        }
        info.Children.Add(actions);body.Children.Add(info);layout.Children.Add(body);Content=card;
        duration=item.Warning?Math.Max(6500,prefs.Seconds*1000):prefs.Seconds*1000;
        Position();if(!IsVisible)Show();
        UpdateLayout();Position();
        if(animate && SystemParameters.ClientAreaAnimation)
        {
            var offset=new TranslateTransform();card.RenderTransform=offset;
            offset.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(8,0,TimeSpan.FromMilliseconds(145)){FillBehavior=FillBehavior.Stop});
            if(cat.Template.FindName("Eyes",cat) is FrameworkElement eyes)
                eyes.BeginAnimation(OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(205)){FillBehavior=FillBehavior.Stop});
        }
        hovering=IsMouseOver;elapsed.Reset();budget=duration;SyncCountdown();
    }
    internal static D.Point Corner(D.Rectangle work,D.Size size,D.Rectangle area,int corner)
    {
        int x=Math.Max(work.Left,work.Right-size.Width-14),y=Math.Max(work.Top,work.Bottom-size.Height-14);
        D.Point[] points=[new(x,y),new(work.Left+14,y),new(x,work.Top+14),new(work.Left+14,work.Top+14)];
        if(corner>0)return points[corner-1];
        return points.OrderBy(p=>{var match=D.Rectangle.Intersect(area,new D.Rectangle(p,size));return match.Width*match.Height;}).First();
    }
    void Position()
    {
        var h=new WindowInteropHelper(this).Handle;
        if(h==IntPtr.Zero || shown==null || !Desktop.GetWindowRect(h,out var r))return;
        var area=shown.Area??new D.Rectangle(F.Cursor.Position,new D.Size(1,1));
        var pos=Corner(F.Screen.FromRectangle(area).WorkingArea,r.Bounds.Size,area,prefs.Corner);
        Desktop.SetWindowPos(h,new IntPtr(-1),pos.X,pos.Y,0,0,0x11);
    }
}
