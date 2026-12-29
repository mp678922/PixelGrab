using System.Drawing;
using System.Drawing.Drawing2D;

namespace PixelGrab;

internal static class PartyEyes
{
    // Atlas columns match the toolbar. Rows hold fixed eye, moving pupil and foreground lid.
    internal static readonly string[] Names=["呆滯","鄙視","水汪汪","愛心眼","螺旋眼","驚恐"];
    internal const int Heart=3;
    static readonly (float X,float Y)[] travel=[(10.32f,9.02f),(9,2),(3.44f,2.46f),(6.02f,4.92f),(4.3f,3.28f),(9,9)];
    static readonly Bitmap atlas=Load();
    static Bitmap Load()
    {
        using var stream=typeof(PartyEyes).Assembly.GetManifestResourceStream("PixelGrab.PartyEyes.png")!;
        using var png=new Bitmap(stream);
        return new Bitmap(png);
    }
    internal static void Draw(Graphics g,int variant,int gazeX,int gazeY)
    {
        var range=travel[variant];
        int x=(int)Math.Round(gazeX*range.X/10),y=(int)Math.Round(gazeY*range.Y/14);
        g.InterpolationMode=InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode=PixelOffsetMode.Half;
        void Layer(int row,int dx=0,int dy=0)=>g.DrawImage(atlas,new Rectangle(dx-24,dy-24,48,48),
            variant*48,row*48,48,48,GraphicsUnit.Pixel);
        lock(atlas){
            Layer(0);
            Layer(1,x,y);
            if(variant==1)Layer(2);
        }
    }
}
