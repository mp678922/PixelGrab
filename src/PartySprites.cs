using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace PixelGrab;

// Decode only on first use. Separate tiles prevent adjacent pixels bleeding into rotated stamps.
internal static class PartySprites
{
    internal const int Side=32, Effects=8, Boss=15, Bills=16, BillCount=5;
    static readonly Bitmap[] tiles=Load();

    static readonly Color[]?[] sources=new Color[Boss-Effects+1][];
    internal static Color[] EffectPixels(int id)
    {
        var tile=tiles[Effects+id];
        lock(tile){
            if(sources[id] is {} cached)return cached;
            var pixels=new Color[Side*tile.Height];
            for(int i=0;i<pixels.Length;i++)pixels[i]=tile.GetPixel(i%Side,i/Side);
            return sources[id]=pixels;
        }
    }

    static Bitmap[] Load()
    {
        using var stream=typeof(PartySprites).Assembly.GetManifestResourceStream("PixelGrab.PartySprites.png")!;
        using var png=new Bitmap(stream);
        using var sheet=new Bitmap(png);
        var result=new Bitmap[Bills+BillCount];
        for(int i=0;i<result.Length;i++){
            var area=new Rectangle(i%8*Side,i/8*Side,Side,Side);
            if(i==Boss)area.Inflate(0,-10);
            result[i]=sheet.Clone(area,PixelFormat.Format32bppArgb);
        }
        return result;
    }

    internal static void Draw(Graphics g,int index,int x=0,int y=0,int width=100,int height=100)
    {
        g.InterpolationMode=InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode=PixelOffsetMode.Half;
        var tile=tiles[index];
        // GIF rendering can overlap a UI preview. GDI+ requires exclusive bitmap access.
        lock(tile)g.DrawImage(tile,new Rectangle(x,y,width,height),0,0,tile.Width,tile.Height,GraphicsUnit.Pixel);
    }
}
