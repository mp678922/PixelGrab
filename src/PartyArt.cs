using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace PixelGrab;

internal enum PartyKind { Drink, Brush, Warp, Eyes, Cat, Drama }

// A seed and canvas coordinates are sufficient for identical previews, undo and GIF replay.
internal sealed record PartyArt(PartyKind Kind,int Variant,int Seed,int GazeX=0,int GazeY=0,
    bool Flip=false,string Sign="",int Density=2)
{
    internal void Paint(Bitmap target,Point[] path,int size)
    {
        if(Kind==PartyKind.Drink){Drink(target,size);return;}
        if(Kind==PartyKind.Warp){Warp(target,path,size);return;}
        using var g=Graphics.FromImage(target);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        if(Kind==PartyKind.Brush){Trail(g,path,size);return;}
        var r=Selection.Between(path[0],path[1]);
        if(r.IsEmpty || r.Width==0 || r.Height==0)return;
        g.TranslateTransform(Flip?r.Right:r.Left,r.Top);
        g.ScaleTransform((Flip?-1:1)*r.Width/100f,r.Height/100f);
        if(Kind==PartyKind.Cat)Cat(g);
        else if(Kind==PartyKind.Eyes)Eyes(g);
        else Drama(g);
    }
    static readonly Color dark=Color.FromArgb(39,25,65), pink=Color.FromArgb(255,92,136),
        gold=Color.FromArgb(255,196,50), mint=Color.FromArgb(89,225,181);
    static readonly Color[] candy=[pink,Color.Coral,gold,mint,Color.DeepSkyBlue,Color.MediumPurple];
    static void Rect(Graphics g,Color c,float x,float y,float w,float h)
    { using var b=new SolidBrush(c);g.FillRectangle(b,x,y,w,h); }
    static void Dot(Graphics g,Color c,float x,float y,float w,float h)
    { using var b=new SolidBrush(c);g.FillEllipse(b,x,y,w,h); }
    static void Poly(Graphics g,Color c,params PointF[] pts)
    { using var b=new SolidBrush(c);g.FillPolygon(b,pts); }
    static void Star(Graphics g,float x,float y,float s,Color c)
    {
        float k=s*.26f;
        Poly(g,c,new(x,y-s),new(x+k,y-k),new(x+s,y),new(x+k,y+k),new(x,y+s),new(x-k,y+k),new(x-s,y),new(x-k,y-k));
    }
    static void Heart(Graphics g,float x,float y,float s,Color c)
    {
        Dot(g,c,x-s,y-s,s*1.12f,s*1.15f);Dot(g,c,x-.12f*s,y-s,s*1.12f,s*1.15f);
        Poly(g,c,new(x-s*.92f,y-s*.16f),new(x+s*.92f,y-s*.16f),new(x,y+s));
    }
    static void Caption(Graphics g,string text,Color c,int x,int y,int w,int h)
    {
        using var font=new Font("Microsoft JhengHei UI",h*.68f,FontStyle.Bold,GraphicsUnit.Pixel);
        using var b=new SolidBrush(c);
        using var fmt=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap};
        var state=g.Save();
        float factor=Math.Min(1,w/Math.Max(1,g.MeasureString(text,font).Width));
        g.TranslateTransform(x,y);g.ScaleTransform(factor,1);
        g.DrawString(text,font,b,new RectangleF(0,0,w/factor,h),fmt);g.Restore(state);
    }
    void Cat(Graphics g)
    {
        g.SmoothingMode=SmoothingMode.None;
        var fur=Color.FromArgb(255,202,123);
        void Block(int x,int y,int w,int h,Color c){Rect(g,dark,x,y,w,h);Rect(g,c,x+4,y+4,w-8,h-8);}
        if(Variant==7){
            Dot(g,Color.White,0,48,36,28);Dot(g,Color.White,64,48,36,28);
            using var halo=new Pen(gold,4);g.DrawEllipse(halo,29,3,42,10);
        }
        if(Variant==2){Rect(g,dark,7,90,86,5);Caption(g,"Z z",dark,58,0,42,25);}
        if(Variant==5){Block(0,2,100,33,Color.Ivory);Caption(g,Sign.Length==0?"!":Sign,dark,5,5,90,27);}
        if(Variant==4){g.TranslateTransform(10,-5);g.RotateTransform(10);}
        int top=Variant switch {5=>33,2=>30,7=>18,_=>10};
        if(Variant is not (0 or 2 or 5))Block(25,55,50,40,fur);
        Block(13,top,20,28,fur);Block(67,top,20,28,fur);
        Rect(g,pink,20,top+7,8,10);Rect(g,pink,72,top+7,8,10);
        Block(9,top+13,82,44,fur);Rect(g,fur,17,top+10,12,14);Rect(g,fur,71,top+10,12,14);
        int y=top+26;
        foreach(int x in new[]{27,65}){
            if(Variant is 2 or 3){Rect(g,dark,x-3,y+5,14,4);if(Variant==3)Rect(g,dark,x,y+1,8,5);}
            else if(Variant==4){using var p=new Pen(dark,4);g.DrawLine(p,x,y,x+9,y+10);g.DrawLine(p,x,y+10,x+9,y);}
            else {Rect(g,dark,x,y,8,12);Rect(g,Color.White,x+1,y,3,4);}
            Rect(g,pink,x-2,y+14,12,5);
        }
        Rect(g,dark,44,y+10,12,Variant==3?14:5);
        if(Variant==3)Rect(g,pink,46,y+18,8,5);
        if(Variant==0)Rect(g,dark,0,top+55,100,5);
        if(Variant==1){Block(60,62,40,16,fur);Rect(g,dark,90,58,8,6);}
        if(Variant==4){Block(6,56,21,30,gold);Rect(g,Color.White,6,54,21,7);}
        if(Variant==6){Block(14,1,72,27,gold);Rect(g,dark,6,24,88,5);Rect(g,dark,46,5,8,16);Block(2,68,96,23,gold);
            for(int x=9;x<87;x+=18)Poly(g,dark,new(x,87),new(x+7,72),new(x+16,72),new(x+9,87));}
        if(Variant is 0 or 2 or 5){Block(15,top+49,20,15,fur);Block(65,top+49,20,15,fur);}
        else if(Variant!=6){Block(19,82,26,16,fur);Block(55,82,26,16,fur);}
    }
    void Eyes(Graphics g)
    {
        int h=Variant switch{1=>46,4=>30,_=>90},y=(100-h)/2;
        Dot(g,dark,5,y,90,h);Dot(g,Color.White,10,y+5,80,h-10);
        int r=Variant switch{1=>12,2=>8,3=>25,4=>7,_=>17};
        int cx=50+GazeX*(40-r)/10,cy=50+GazeY*(h/2-5-r)/14;
        Dot(g,Variant==5?Color.Red:dark,cx-r,cy-r,2*r,2*r);
        if(Variant==3){Dot(g,Color.White,cx-16,cy-18,18,18);Dot(g,Color.LightBlue,cx+7,cy+5,11,11);}
        if(Variant==1){using var brow=new Pen(dark,6);g.DrawLine(brow,6,10,94,27);}
        if(Variant==5){
            using var beam=new Pen(Color.Red,6);g.DrawLine(beam,cx,cy,cx+GazeX*2,99);
            using var core=new Pen(Color.White,2);g.DrawLine(core,cx,cy,cx+GazeX*2,99);
        }
    }
    void Drama(Graphics g)
    {
        var rand=new Random(Seed);
        switch(Variant){
            case 0:
                g.TranslateTransform(50,50);
                for(int i=0;i<72;i++){g.RotateTransform(5);Poly(g,i%3==0?gold:dark,new(-1,-50),new(1,-50),new(0,-rand.Next(22,46)));}
                break;
            case 1:
                using(var light=new LinearGradientBrush(new Point(0,0),new Point(0,100),Color.FromArgb(220,Color.LemonChiffon),Color.FromArgb(12,gold)))
                    g.FillPolygon(light,new Point[]{new(40,0),new(60,0),new(100,100),new(0,100)});
                for(int i=0;i<18;i++)Star(g,rand.Next(5,95),rand.Next(5,95),rand.Next(2,7),Color.Gold);
                break;
            case 2:
                for(int i=0;i<8;i++)Dot(g,Color.FromArgb(100,dark),rand.Next(76),rand.Next(8,58),22,23);
                for(int i=0;i<3;i++)for(int x=0;x<=80;x+=10)
                    Poly(g,i==0?Color.OrangeRed:i==1?Color.Orange:Color.Yellow,new(x,100),new(x+rand.Next(6,20),rand.Next(28,59)+i*18),new(x+20,100));
                break;
            case 3:
                g.TranslateTransform(50,50);
                using(var p=new Pen(Color.Crimson,9))for(int i=0;i<4;i++){g.DrawBezier(p,7,-43,7,-14,16,-7,43,-7);g.RotateTransform(90);}
                break;
            case 4:
                Poly(g,dark,new(1,18),new(29,48),new(50,3),new(71,48),new(99,18),new(84,92),new(16,92));
                Poly(g,gold,new(8,31),new(30,56),new(50,14),new(70,56),new(92,31),new(80,87),new(20,87));
                Dot(g,pink,42,51,16,22);Star(g,88,12,11,Color.Gold);Rect(g,Color.White,22,78,56,4);break;
            case 5:
                Dot(g,Color.Gainsboro,1,38,60,30);Dot(g,Color.Gainsboro,39,38,60,30);
                Dot(g,dark,22,10,56,68);Rect(g,dark,22,40,56,48);Rect(g,dark,12,86,76,11);
                Dot(g,Color.Silver,26,14,48,60);Rect(g,Color.Silver,26,45,48,39);Caption(g,"RIP",dark,28,28,44,35);break;
            case 6:
                for(int i=0;i<14;i++){double a=i*Math.PI/7;Heart(g,50+39*(float)Math.Cos(a),50+39*(float)Math.Sin(a),rand.Next(4,11),i%2==0?pink:Color.HotPink);}
                break;
            case 7:
                Rect(g,dark,1,8,98,84);Rect(g,Color.Crimson,5,52,90,29);Rect(g,pink,5,52,90,6);
                for(int i=1;i<10;i++)Rect(g,dark,5+9*i,52,.6f,29);
                Caption(g,"Lv.99  "+(Sign.Length==0?"BOSS":Sign),Color.White,5,10,90,42);break;
        }
    }
    void Trail(Graphics g,Point[] path,int size)
    {
        if(Variant==3 && path.Length>1){
            var state=g.Save();
            foreach(var c in candy){
                using var p=new Pen(c,size/6f+1){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
                if(c==candy[0])g.TranslateTransform(0,-size*5/12f);
                g.DrawLines(p,path);g.TranslateTransform(0,size/6f);
            }
            g.Restore(state);return;
        }
        var rng=new Random(Seed);int count=0;
        void Stamp(float x,float y,float angle)
        {
            var state=g.Save();
            g.TranslateTransform(x,y);g.RotateTransform(Variant==4?angle:rng.Next(-25,26));
            float s=size*rng.Next(72,104)/10000f;g.ScaleTransform(s,s);
            var color=candy[rng.Next(candy.Length)];
            switch(Variant){
                case 0:
                    for(int j=0;j<6;j++){Dot(g,color,-16,-48,32,42);g.RotateTransform(60);}
                    Dot(g,Color.White,-19,-19,38,38);Dot(g,gold,-14,-14,28,28);break;
                case 1:Heart(g,0,0,44,pink);break;
                case 2:Star(g,0,0,46,Color.Orange);Star(g,0,0,32,Color.LightYellow);break;
                case 3:foreach(var c in candy){Rect(g,c,-40,-36,80,12);g.TranslateTransform(0,12);}break;
                case 4:
                    g.TranslateTransform(count%2==0?-15:15,0);Dot(g,dark,-24,-2,48,36);
                    for(int j=0;j<4;j++)Dot(g,dark,-33+j*17,-30+(j==0||j==3?10:0),14,20);break;
                case 5:Rect(g,dark,-49,-28,98,56);Rect(g,mint,-45,-24,90,48);Dot(g,Color.White,-18,-18,36,36);Caption(g,"$",dark,-16,-18,32,36);break;
            }
            count++;g.Restore(state);
        }
        float next=0;
        if(path.Length==1)Stamp(path[0].X,path[0].Y,0);
        for(int i=1;i<path.Length;i++){
            Point a=path[i-1],b=path[i];float dx=b.X-a.X,dy=b.Y-a.Y;
            float length=(float)Math.Sqrt(dx*dx+dy*dy);if(length==0)continue;
            while(next<=length){
                Stamp(a.X+dx*next/length,a.Y+dy*next/length,(float)(Math.Atan2(dy,dx)*180/Math.PI+90));
                next+=Math.Max(4,size*(1.55f-.32f*Density));
            }
            next-=length;
        }
    }
    // Read a single scanline before writing it. No second full-size filter buffer.
    void Drink(Bitmap bmp,int strength)
    {
        int w=bmp.Width,h=bmp.Height;
        var data=bmp.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadWrite,PixelFormat.Format32bppArgb);
        try{
            int[] src=new int[w],dst=new int[w];
            for(int y=0;y<h;y++){
                var row=IntPtr.Add(data.Scan0,y*data.Stride);
                Marshal.Copy(row,src,0,w);
                int shift=(int)(strength*(Math.Sin(y*.042+Seed%50)*1.7+((double)y/h-.5)*3));
                for(int x=0;x<w;x++){
                    int u=Compat.Clamp(x+shift,0,w-1);
                    int a=src[u],b=src[Math.Min(w-1,u+strength*2)],c=src[Math.Max(0,u-strength)];
                    dst[x]=(a & unchecked((int)0xff000000)) | (((a&0xff0000)+(b&0xff0000))>>1 & 0xff0000)
                        | (((a&0xff00)*3+(c&0xff00))>>2 & 0xff00) | (((b&255)+(c&255))>>1);
                }
                Marshal.Copy(dst,0,row,w);
            }
        } finally {bmp.UnlockBits(data);}
    }
    internal void Warp(Bitmap bmp,Point[] path,int size,bool continuation=false)
    {
        int r=Math.Max(3,size/2);
        int[] src=new int[4*r*r],row=new int[2*r];
        var frame=new Rectangle(0,0,bmp.Width,bmp.Height);
        Point last=path[0];
        for(int step=0;step<path.Length;step++){
            Point p=path[step];
            if(step==0 && (Variant==0 || continuation))continue;
            var center=Variant==0?last:p;
            var area=Rectangle.Intersect(frame,new Rectangle(center.X-r,center.Y-r,2*r,2*r));
            if(area.Width<2||area.Height<2)continue;
            int w=area.Width,h=area.Height;
            var data=bmp.LockBits(area,ImageLockMode.ReadWrite,PixelFormat.Format32bppArgb);
            try{
                for(int y=0;y<h;y++)Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),src,y*w,w);
                for(int y=0;y<h;y++){
                    int dy=y+area.Y-center.Y;
                    for(int x=0;x<w;x++){
                        int dx=x+area.X-center.X;
                        float f=1-(dx*dx+dy*dy)/(float)(r*r);
                        if(f<=0){row[x]=src[y*w+x];continue;}
                        f*=f;
                        float u=x,v=y;
                        if(Variant==0){u-=Compat.Clamp(p.X-last.X,-r/2,r/2)*f;v-=Compat.Clamp(p.Y-last.Y,-r/2,r/2)*f;}
                        else if(Variant==3){u+=dy*f*.55f;v-=dx*f*.55f;}
                        else {float amount=Variant==1?-.42f:.42f;u+=dx*f*amount;v+=dy*f*amount;}
                        row[x]=src[Compat.Clamp((int)(v+.5f),0,h-1)*w+Compat.Clamp((int)(u+.5f),0,w-1)];
                    }
                    Marshal.Copy(row,0,IntPtr.Add(data.Scan0,y*data.Stride),w);
                }
            }finally{bmp.UnlockBits(data);}
            last=p;
        }
    }
}
