using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Point=System.Drawing.Point;
using Mark=PixelGrab.EditorDocument.Mark;

namespace PixelGrab;

internal sealed partial class Editor
{
    int lastSurprise=-1;
    long lastRoll;
    void React(bool rush=false,bool roll=false)
    {
        if(catHead==null)return;
        bool fast=roll && Compat.Milliseconds-lastRoll<1400;
        if(roll)lastRoll=Compat.Milliseconds;
        bool tipsy=partyMode && Cups>0;
        bool eyes=partyMode && !pointer && partyKind==PartyKind.Eyes;
        bool flowers=partyMode && !pointer && partyKind==PartyKind.Brush;
        bool crowded=partyMode && doc.Recipe.OfType<Mark>().Count(m=>m.Art?.Kind==PartyKind.Cat)>=5;
        foreach(var name in new[]{"Glint","Shades"})
            if(catHead.Template.FindName(name,catHead) is FrameworkElement part)
                part.Visibility=When(partyMode&&!rush&&!eyes);
        if(catHead.Template.FindName("Eyes",catHead) is FrameworkElement pupils){
            pupils.RenderTransformOrigin=new(.5,.5);
            pupils.RenderTransform=eyes||rush?new ScaleTransform(1.2,1.42):System.Windows.Media.Transform.Identity;
        }
        if(catHead.Template.FindName("Mood",catHead) is System.Windows.Shapes.Path badge){
            badge.Fill=fast||flowers?Brushes.Gold:Brushes.Crimson;
            badge.Data=!partyMode?null:fast?Geometry.Parse("M14 0H20L16 5H19L11 11L14 6H11Z"):
                flowers?Geometry.Parse("M5 0H9V3H12V7H9V10H5V7H2V3H5Z"):
                tipsy?Geometry.Parse("M3 18H10V21H3ZM20 18H27V21H20Z"):
                crowded&&!rush?Geometry.Parse("M10 19H13V21H17V19H20V22H10Z"):null;
        }
        if(!SystemParameters.ClientAreaAnimation)return;
        var t=(TranslateTransform)catHead.RenderTransform;
        var pulse=new DoubleAnimation(0,fast?-5:-3,TimeSpan.FromMilliseconds(115)){
            AutoReverse=true,RepeatBehavior=new RepeatBehavior(rush||fast?3:1),FillBehavior=FillBehavior.Stop};
        t.BeginAnimation(tipsy?TranslateTransform.XProperty:TranslateTransform.YProperty,pulse);
    }
    // Sample a few pixels in each candidate, not the entire screenshot.
    Point QuietSpot(int side,IEnumerable<Mark> pending)
    {
        int w=bitmap.Width,h=bitmap.Height;
        var occupied=new List<D.Rectangle>();
        for(int i=0;i<doc.Recipe.Length;i++)
            if(doc.GetObject(i) is {} item)occupied.Add(item.Bounds);
        foreach(var m in pending)
            if(m.Art?.Sticker==true)occupied.Add(Selection.Between(m.Path[0],m.Path[1]));
        double best=double.MaxValue;Point result=new(w/2,h/2);
        int margin=Math.Min(12,side/6);
        bool horizontal=w>=5*(side+margin),vertical=h>=5*(side+margin);
        int mx=Math.Min(margin,(w-side)/2),my=Math.Min(margin,(h-side)/2);
        for(int i=0;i<16;i++){
            bool leftRight=horizontal && (!vertical || i%4<2);
            int left=leftRight?(i%2==0?mx:w-side-mx):dice.Next(mx,w-side-mx+1);
            int top=leftRight?dice.Next(my,h-side-my+1):(i%2==0?my:h-side-my);
            var r=new D.Rectangle(left,top,side,side);
            double score=dice.NextDouble();
            foreach(var b in occupied){
                var overlap=D.Rectangle.Intersect(r,b);
                score+=1000d*overlap.Width*overlap.Height/(r.Width*r.Height);
            }
            double sum=0,square=0;
            for(int y=0;y<4;y++)for(int x=0;x<4;x++){
                var c=bitmap.GetPixel(r.Left+(2*x+1)*r.Width/8,r.Top+(2*y+1)*r.Height/8);
                double value=(c.R+c.G+c.B)/3d;
                sum+=value;square+=value*value;
            }
            score+=Math.Sqrt(Math.Max(0,square/16-sum*sum/256));
            if(score<best){best=score;result=new(r.Left+r.Width/2,r.Top+r.Height/2);}
        }
        return result;
    }
    internal void RandomParty()
    {
        Select(null);
        int roll;
        do{roll=dice.Next(4)==0?dice.Next(4,10):dice.Next(4);}while(roll==lastSurprise);
        lastSurprise=roll;
        AddSurprise(roll);
    }
    static readonly int[] accents=[0,1,2,3,4,6];
    internal void AddSurprise(int roll)
    {
        // Keep each accent in the outer fifth. Use the long axis on narrow strips.
        int shortest=Math.Min(bitmap.Width,bitmap.Height);
        int side=Math.Min(64,Math.Min(shortest,Math.Max(shortest/6,Math.Min(16,Math.Max(bitmap.Width,bitmap.Height)/6))));
        if(side<4)return;
        var group=new List<Mark>();
        void Add(PartyKind kind,int variant,int size,Point? at=null){
            var spot=at??QuietSpot(size,group);
            var art=new PartyArt(kind,variant,dice.Next());
            group.Add(kind==PartyKind.Brush
                ?new Mark(Tool.Party,[spot],D.Color.Empty,size,Art:art)
                :Sticker(art,spot,size));
        }
        const int cat=PartySprites.Side;
        int eye=Math.Min(32,Math.Max(8,side*2/3));
        // A small canvas gets a single detail instead of a shrunk cat or a crowd.
        if(side<cat && roll is not (1 or 2 or 3)){
            if(roll is 7 or 9)Add(PartyKind.Eyes,roll==7?PartyEyes.Heart:dice.Next(PartyEyes.Names.Length),Math.Min(side,eye));
            else if(roll is 5 or 6 or 8)Add(PartyKind.Drama,roll==5?4:roll==6?2:1,side);
            else Add(PartyKind.Brush,dice.Next(3),Math.Max(4,side*2/3));
        }else switch(roll){
            case 0:Add(PartyKind.Cat,dice.Next(8),cat);break;
            case 1:Add(PartyKind.Eyes,dice.Next(PartyEyes.Names.Length),Math.Min(side,eye));break;
            case 2:Add(PartyKind.Drama,accents[dice.Next(accents.Length)],side);break;
            case 3:
                int brush=dice.Next(6);
                Add(PartyKind.Brush,brush,Math.Max(4,side*2/3));break;
            case 4:
                for(int i=0;i<(side<48?1:3);i++)Add(PartyKind.Cat,4,cat);break;
            case 5:
                if(side<48){Add(PartyKind.Drama,4,side);break;}
                var p=QuietSpot(48,group);
                Add(PartyKind.Cat,3,cat,new(p.X,p.Y+8));
                Add(PartyKind.Drama,4,20,new(p.X,p.Y-14));break;
            case 6:Add(PartyKind.Drama,2,side/2);Add(PartyKind.Cat,6,cat);break;
            case 7:Add(PartyKind.Drama,6,side);Add(PartyKind.Eyes,PartyEyes.Heart,eye);break;
            case 8:Add(PartyKind.Drama,1,side);Add(PartyKind.Cat,7,cat);break;
            default:for(int i=0;i<(side<48?2:7);i++)Add(PartyKind.Eyes,dice.Next(PartyEyes.Names.Length),eye);break;
        }
        doc.AddGroup(group.ToArray());UpdateImage();React(roll:true);
    }

}
