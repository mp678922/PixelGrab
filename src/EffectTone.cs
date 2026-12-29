using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Numerics;
using System.Runtime.InteropServices;

namespace PixelGrab;

// A stroke stores its two small, immutable layers. Replaying a GIF never samples a new frame.
internal sealed class EffectTone
{
    const int N=PartySprites.Side;
    readonly int[] ink,light;
    readonly int height;
    // Scratch space belongs to the rendering thread, never to an undo snapshot.
    [ThreadStatic] static Vector4[]? scratch;
    static readonly float[] linear=Enumerable.Range(0,256).Select(i=>
        (float)(i<=10?i/3294.6:Math.Pow((i/255d+.055)/1.055,2.4))).ToArray();
    static readonly int[] turns=[-24,-20,-25,18,-24,25,-28,12];
    static float Limit(float x)=>Math.Min(1,Math.Max(0,x));
    static float Root(float x)=>(float)Math.Pow(x,1d/3);
    static float Cube(float x)=>x*x*x;
    static Vector3 Lab(Color color)
    {
        float r=linear[color.R],g=linear[color.G],b=linear[color.B];
        float l=Root(.4122215f*r+.5363325f*g+.051446f*b);
        float m=Root(.2119035f*r+.6806995f*g+.107397f*b);
        float s=Root(.0883025f*r+.2817188f*g+.6299787f*b);
        return new(.210454f*l+.793618f*m-.004072f*s,
            1.977998f*l-2.428592f*m+.450594f*s,.025904f*l+.782772f*m-.808676f*s);
    }
    static Vector3 Rgb(float l,Vector2 ab)
    {
        float x=Cube(l+.396338f*ab.X+.215804f*ab.Y);
        float y=Cube(l-.105561f*ab.X-.063854f*ab.Y);
        float z=Cube(l-.089484f*ab.X-1.291486f*ab.Y);
        return new(4.076742f*x-3.307712f*y+.23097f*z,-1.268438f*x+2.609757f*y-.341319f*z,
            -.004196f*x-.703419f*y+1.707615f*z);
    }
    static bool Fits(Vector3 c)=>c.X>=0 && c.Y>=0 && c.Z>=0 && c.X<=1 && c.Y<=1 && c.Z<=1;
    static float Srgb(float v)=>v<=.0031308f?12.92f*v:1.055f*(float)Math.Pow(v,1/2.4)-.055f;
    // Bring chroma back into sRGB along a constant hue, especially near white.
    static Vector4 Pixel(float l,Vector2 ab,float alpha)
    {
        l=Math.Max(.09f,Math.Min(.985f,l));
        var rgb=Rgb(l,ab);
        if(!Fits(rgb)){
            float lo=0,hi=1;
            for(int n=0;n<7;n++){
                float q=(lo+hi)*.5f;
                if(Fits(Rgb(l,ab*q)))lo=q;else hi=q;
            }
            rgb=Rgb(l,ab*lo);
        }
        return new Vector4(Srgb(rgb.X),Srgb(rgb.Y),Srgb(rgb.Z),1)*alpha;
    }
    static int Pack(Vector4 c)
    {
        int Byte(float v)=>(int)(Limit(v)*255+.5f);
        return Byte(c.W)<<24|Byte(c.X)<<16|Byte(c.Y)<<8|Byte(c.Z);
    }
    static Vector2 Turn(Vector2 ab,float degrees)
    {
        double rad=degrees*Math.PI/180;
        float x=(float)Math.Cos(rad),y=(float)Math.Sin(rad);
        return new(ab.X*x-ab.Y*y,ab.X*y+ab.Y*x);
    }
    static Vector2 Chroma(Vector3 c)=>new(c.Y,c.Z);
    // A fixed sample budget for any canvas, aligned to the transformed sprite.
    static Vector3[] Sample(Bitmap image,Rectangle area,PartyArt art)
    {
        var cells=new Vector3[64];
        double angle=art.Angle*Math.PI/180,c=Math.Cos(angle),s=Math.Sin(angle);
        int w=image.Width,h=image.Height;
        for(int i=0;i<64;i++){
            double x=(i%8-3.5)*area.Width/8*(art.Flip?-1:1),y=(i/8-3.5)*area.Height/8;
            if(art.Variant==7 && !string.IsNullOrWhiteSpace(art.Sign))y=y*.56+area.Height*.22;
            int u=Compat.Clamp((int)(area.Left+area.Width*.5+c*x-s*y),0,w-1);
            int v=Compat.Clamp((int)(area.Top+area.Height*.5+s*x+c*y),0,h-1);
            var p=image.GetPixel(u,v);
            cells[i]=Vector3.Lerp(Vector3.UnitX,Lab(p),p.A/255f);
        }
        return cells;
    }
    static Vector3 Local(Vector3[] cells,int x,int y,int height)
    {
        float u=7f*x/(N-1),v=7f*y/(height-1);
        int a=Math.Min(6,(int)u),b=Math.Min(6,(int)v),i=b*8+a;
        return Vector3.Lerp(Vector3.Lerp(cells[i],cells[i+1],u-a),
            Vector3.Lerp(cells[i+8],cells[i+9],u-a),v-b);
    }

    internal EffectTone(Bitmap image,Rectangle area,PartyArt art)
    {
        int id=art.Variant;
        var pixels=PartySprites.EffectPixels(id);
        height=pixels.Length/N;
        var cells=Sample(image,area,art);
        ink=new int[pixels.Length];light=new int[pixels.Length];
        var temp=scratch??=new Vector4[N*N];
        var glow=new Vector4[pixels.Length];
        var rim=new Vector4[pixels.Length];
        for(int i=0;i<pixels.Length;i++){
            Color p=pixels[i];if(p.A==0)continue;
            int x=i%N,y=i/N;
            var bg=Local(cells,x,y,height);
            var fg=Lab(p);
            float white=Limit((bg.X-.59f)/.36f),black=Limit((.52f-bg.X)/.42f);
            float need=Limit((.38f-Math.Abs(fg.X-bg.X))/.33f);
            var ab=Chroma(fg);var env=Chroma(bg);
            float sat=ab.Length(),surround=env.Length(),turn=0;
            if(sat>.022f && surround>.027f){
                float delta=(float)(Math.Atan2(ab.Y*env.X-ab.X*env.Y,Vector2.Dot(ab,env))*180/Math.PI);
                float near=Limit((39-Math.Abs(delta))/28)*Limit((surround-.027f)/.055f);
                // Prefer a consistent direction on nearly identical hues to avoid speckling.
                float bias=Limit((Math.Abs(delta)-8)/12);
                turn=near*(turns[id]*(1-bias)+Math.Sign(delta)*Math.Abs(turns[id])*bias);
                if(Math.Abs(delta)>120)ab*=.94f;
            }
            float alpha=p.A/255f;
            float gain=1.08f+.09f*white-.17f*black;
            float l=fg.X+(.035f+.16f*need)*black*(1-.8f*fg.X)
                -(.04f+.185f*need)*white*Limit(fg.X/.56f);
            // Rays and the base of the fire use denser translucent pigment than the outer halo.
            if(alpha<.4f || (id is 1 or 2 && alpha<.59f)){
                // Bend the glow toward a related hue before fading out. Avoid mixing
                // opposing hues through grey. On white use a lighter, less saturated tint.
                float bend=id switch{0 or 1 or 4=>-12,2=>-10,6=>-8,5=>9,_=>4};
                var tint=Turn(ab,turn*.75f+bend)*(.94f-.22f*white);
                if(Vector2.Dot(tint,env)>0)tint=Vector2.Lerp(tint,env,.12f);
                float mid=fg.X+(.92f-fg.X)*white*.52f;
                if(id==1){
                    // Warm amber midtones separate yellow rays from a gold background.
                    float gold=Limit((env.Y-.04f)/.10f)*Limit((.135f-Math.Abs(env.X))/.08f);
                    mid-=white*.15f+gold*.09f;
                    tint=Vector2.Lerp(tint,new Vector2(.125f,.125f),gold*.84f);
                    alpha*=1+gold*.38f;
                }
                if(id==2 && alpha>.4f && fg.X>.88f){
                    // Keep the yellow flame core distinct from the orange surround.
                    ink[i]=Pack(Pixel(fg.X,ab,alpha));
                    continue;
                }
                glow[i]=Pixel(mid,tint,alpha*(1-.38f*white));
                continue;
            }
            // Keep a honey midtone rather than dull olive when darkening gold on white.
            if(id is 0 or 1 or 2 or 4 && fg.X>.77f && ab.Y>.06f)
                turn-=white*Limit((.075f-surround)/.06f)*13;
            var color=Turn(ab,turn)*gain;
            if(fg.X>.91f && sat<.09f)l+=.66f*(fg.X-l);
            ink[i]=Pack(Pixel(l,color,alpha));
            // Only reinforce an edge if the composited stroke is still close to its background.
            float gap=alpha*new Vector3(l-bg.X,color.X-env.X,color.Y-env.Y).Length();
            if(gap>=.21f || alpha<.59f)continue;
            float amount=Limit((.21f-gap)/.16f)*.52f;
            var edge=Pixel(bg.X>.59f?.38f:.93f,Turn(color,turn*.28f)*.74f,amount);
            void Border(int j){if(pixels[j].A<100 && rim[j].W<edge.W)rim[j]=edge;}
            if(x>0)Border(i-1);if(x<N-1)Border(i+1);
            if(y>0)Border(i-N);if(y<height-1)Border(i+N);
        }
        // Filter only the premultiplied glow. Keep the pixel art above it sharp.

        void Blur(Vector4[] from,Vector4[] to,int step){
            for(int i=0;i<light.Length;i++){
                int t=step==1?i%N:i/N,len=step==1?N:height;
                var sum=6*from[i];
                if(t>0)sum+=4*from[i-step];if(t>1)sum+=from[i-2*step];
                if(t<len-1)sum+=4*from[i+step];if(t<len-2)sum+=from[i+2*step];
                to[i]=sum/16;
            }
        }
        Blur(glow,temp,1);Blur(temp,glow,N);
        for(int i=0;i<light.Length;i++)light[i]=Pack(rim[i]+glow[i]*(1-rim[i].W));
    }
    internal void Draw(Graphics g,Rectangle destination)
    {
        using var tile=new Bitmap(N,height,PixelFormat.Format32bppPArgb);
        void Layer(int[] pixels,InterpolationMode interpolation){
            var data=tile.LockBits(new Rectangle(0,0,N,height),ImageLockMode.WriteOnly,tile.PixelFormat);
            try{Marshal.Copy(pixels,0,data.Scan0,pixels.Length);}finally{tile.UnlockBits(data);}
            g.InterpolationMode=interpolation;
            g.DrawImage(tile,destination,0,0,N,height,GraphicsUnit.Pixel);
        }
        g.PixelOffsetMode=PixelOffsetMode.Half;
        Layer(light,InterpolationMode.Bilinear);
        Layer(ink,InterpolationMode.NearestNeighbor);
    }
}
