using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace PixelGrab;

internal enum PartyKind { Drink, Brush, Warp, Eyes, Cat, Drama }

// A seed and canvas coordinates are sufficient for identical previews, undo and GIF replay.
internal sealed record PartyArt(PartyKind Kind,int Variant,int Seed,int GazeX=0,int GazeY=0,
    bool Flip=false,string Sign="",int Density=2,float Angle=0)
{
    internal EffectTone? Tone {get;init;}
    internal bool Sticker=>Kind is PartyKind.Cat or PartyKind.Eyes or PartyKind.Drama;
    internal PartyArt Facing(double dx,double dy,double radius)
    {
        double length=Math.Max(Math.Max(1,radius),Math.Sqrt(dx*dx+dy*dy));
        double a=Angle*Math.PI/180,c=Math.Cos(a),s=Math.Sin(a);
        return this with {GazeX=(int)(10*(dx*c+dy*s)/length)*(Flip?-1:1),GazeY=(int)(14*(dy*c-dx*s)/length)};
    }
    internal void Paint(Bitmap target,Point[] path,int size)
    {
        if(Kind==PartyKind.Drink){Drink(target,size);return;}
        if(Kind==PartyKind.Warp){Warp(target,path,size);return;}
        using var g=Graphics.FromImage(target);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        if(Kind==PartyKind.Brush){Trail(g,path,size);return;}
        var r=Selection.Between(path[0],path[1]);
        if(r.IsEmpty || r.Width==0 || r.Height==0)return;
        g.TranslateTransform(r.Left+r.Width*.5f,r.Top+r.Height*.5f);
        if(Angle!=0)g.RotateTransform(Angle);
        g.ScaleTransform((Flip?-1:1)*r.Width/100f,r.Height/100f);
        g.TranslateTransform(-50,-50);
        if(Kind==PartyKind.Cat)PartySprites.Draw(g,Variant);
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

    void Eyes(Graphics g)
    {
        int h=Variant switch{1=>46,4=>30,_=>90},y=(100-h)/2;
        Dot(g,dark,5,y,90,h);Dot(g,Color.White,10,y+5,80,h-10);
        int r=Variant switch{1=>12,2=>8,3=>25,4=>7,_=>17};
        int cx=50+GazeX*(40-r)/10,cy=50+GazeY*(h/2-5-r)/14;
        Dot(g,Variant==5?Color.Red:dark,cx-r,cy-r,2*r,2*r);
        switch(Variant){
            case 6:
                using(var vein=new Pen(Color.IndianRed,1.8f))
                    for(int i=0;i<10;i++){
                        double a=i*Math.PI/5;
                        PointF At(double d,double f)=>new(50+(float)(d*Math.Cos(f)),50+(float)(d*Math.Sin(f)));
                        g.DrawLines(vein,new[]{At(40,a),At(32,a+.08),At(27,a-.04)});
                    }
                break;
            case 7:Heart(g,cx,cy,15,pink);break;
            case 8:Star(g,cx,cy,17,gold);break;
            case 9:Caption(g,"$",mint,cx-13,cy-16,26,32);break;
            case 10:
                using(var line=new Pen(Color.White,2.2f)){
                    PointF prev=new(cx,cy);
                    for(int i=1;i<=54;i++){
                        PointF next=new(cx+(float)Math.Cos(i*.28)*i*.26f,cy+(float)Math.Sin(i*.28)*i*.26f);
                        g.DrawLine(line,prev,next);prev=next;
                    }
                }
                break;
            case 11:
                Dot(g,Color.White,cx-10,cy-11,9,9);
                Poly(g,Color.DeepSkyBlue,new(78,57),new(68,81),new(88,81));
                Dot(g,Color.DeepSkyBlue,68,72,20,20);Dot(g,Color.White,73,78,5,7);break;
        }
        if(Variant==3){Dot(g,Color.White,cx-16,cy-18,18,18);Dot(g,Color.LightBlue,cx+7,cy+5,11,11);}
        if(Variant==1){using var brow=new Pen(dark,6);g.DrawLine(brow,6,10,94,27);}
        if(Variant==5){
            using var beam=new Pen(Color.Red,6);g.DrawLine(beam,cx,cy,cx+GazeX*2,99);
            using var core=new Pen(Color.White,2);g.DrawLine(core,cx,cy,cx+GazeX*2,99);
        }
    }
    void Drama(Graphics g)
    {
        int index=PartySprites.Effects+Variant;
        bool caption=index==PartySprites.Boss && !string.IsNullOrWhiteSpace(Sign);
        if(caption){
            Rect(g,Color.FromArgb(164,dark),4,6,92,36);
            Caption(g,Sign,Color.White,5,6,90,36);
        }
        int y=caption?44:0;
        if(Tone!=null)Tone.Draw(g,new Rectangle(0,y,100,100-y));
        else PartySprites.Draw(g,index,0,y,100,100-y);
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
                case 5:
                    int pose=((Seed & int.MaxValue)%PartySprites.BillCount+count)%PartySprites.BillCount;
                    PartySprites.Draw(g,PartySprites.Bills+pose,-50,-50);
                    break;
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
