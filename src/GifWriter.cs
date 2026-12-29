using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace PixelGrab;

// Streaming GIF89a. One global colour table, two indexed frames and a bounded
// LZW dictionary. Delay is patched when the next distinct frame arrives.
internal sealed class GifWriter(Stream output, int loops = 0, bool lite = false, bool fullFrames = false)
{
    readonly BinaryWriter writer = new(output,System.Text.Encoding.ASCII,true);
    readonly int[] dictionary = new int[8192], codes = new int[8192];
    readonly byte[] block = new byte[255];
    readonly byte[] map = new byte[32768];
    byte[] current = [], last = [];
    int[] row = [];
    int width, height, used, bits, packed;
    long delayOffset, lastTime;
    int Depth => lite ? 7 : 8;
    internal int Written { get; private set; }

    static int Bin(int rgb) => (rgb>>9&31744)|(rgb>>6&992)|(rgb>>3&31);
    void Begin(Bitmap frame)
    {
        width=frame.Width; height=frame.Height;
        if(width>65535 || height>65535 || (long)width*height>20000000) throw new InvalidDataException(L.T("GIF 畫面過大，請縮小尺寸。"));
        current=new byte[width*height]; last=new byte[current.Length]; row=new int[width];
        writer.Write(System.Text.Encoding.ASCII.GetBytes("GIF89a"));
        writer.Write((ushort)width); writer.Write((ushort)height);
        writer.Write((byte)(0xf0|Depth-1)); writer.Write((ushort)0);
        // Reserve colours for the actual desktop theme and flat UI fills.
        int n=lite?4:5, cube=n*n*n, shades=lite?12:24;
        for(int i=0;i<cube+shades;i++)
        {
            int gray=(i-cube+1)*255/(shades+1);
            foreach(int v in new[]{i/n/n,i/n%n,i%n})
                writer.Write((byte)(i<cube ? (v*255+(n-1)/2)/(n-1) : gray));
        }
        int Level(int v) => (v*(n-1)+15)/31;
        for(int i=0;i<map.Length;i++)
        {
            int r=i>>10,g=i>>5&31,b=i&31;
            int gray=((r+g+b)*(shades+1)+46)/93;
            map[i]=(byte)(Math.Max(r,Math.Max(g,b))-Math.Min(r,Math.Min(g,b))<=1 && gray>0 && gray<=shades
                ? cube+gray-1 : (Level(r)*n+Level(g))*n+Level(b));
        }
        int[] freq=new int[map.Length],colors=new int[map.Length];
        var data=frame.LockBits(new Rectangle(Point.Empty,frame.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
        try
        {
            for(int y=0;y<height;y+=Math.Max(1,height/160))
            {
                Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),row,0,width);
                for(int x=0;x<width;x+=Math.Max(1,width/240))
                {
                    int k=Bin(row[x]);freq[k]++;colors[k]=row[x];
                }
            }
        }
        finally {frame.UnlockBits(data);}
        int slot=cube+shades;
        foreach(int k in Enumerable.Range(0,freq.Length).Where(i=>freq[i]>0).OrderByDescending(i=>freq[i]).Take((1<<Depth)-slot))
        {
            map[k]=(byte)slot++;
            writer.Write((byte)(colors[k]>>16));writer.Write((byte)(colors[k]>>8));writer.Write((byte)colors[k]);
        }
        while(slot++<(1<<Depth)) writer.Write(new byte[3]);
        if(loops!=1)
        {
            writer.Write(new byte[]{33,255,11});
            writer.Write(System.Text.Encoding.ASCII.GetBytes("NETSCAPE2.0"));
            writer.Write((byte)3); writer.Write((byte)1); writer.Write((ushort)Compat.Clamp(loops-1,0,65535)); writer.Write((byte)0);
        }
    }
    void Delay(long now)
    {
        long end=output.Position;
        output.Position=delayOffset;
        writer.Write((ushort)Math.Min(65535L,Math.Max(2L,(now-lastTime+5)/10)));
        output.Position=end;
    }
    public void Add(Bitmap frame,long time)
    {
        if(Written==0) Begin(frame);
        if(frame.Width!=width || frame.Height!=height) throw new InvalidDataException(L.T("GIF 畫格尺寸不同。"));
        int left=width,top=height,right=-1,bottom=-1;
        var data=frame.LockBits(new Rectangle(Point.Empty,frame.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
        try
        {
            for(int y=0;y<height;y++)
            {
                Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),row,0,width);
                int start=width,end=-1;
                for(int x=0,j=y*width;x<width;x++,j++)
                {
                    int rgb=row[x];
                    byte c=map[Bin(rgb)];
                    current[j]=c;
                    if(c!=last[j]) { if(start==width) start=x; end=x; }
                }
                if(end>=0) { left=Math.Min(left,start); right=Math.Max(right,end); top=Math.Min(top,y); bottom=y; }
            }
        }
        finally { frame.UnlockBits(data); }
        if(fullFrames || Written==0 || Written%80==0 && bottom>=0)
        { left=top=0; right=width-1; bottom=height-1; }
        if(bottom<0)
        {
            if(time-lastTime<650000) return;
            top=left=bottom=right=0;
        }
        time=((time+5)/10)*10;
        if(Written>0) Delay(time);
        lastTime=time;
        writer.Write(new byte[]{33,249,4,4});
        delayOffset=output.Position; writer.Write(0);
        writer.Write((byte)44); writer.Write((ushort)left); writer.Write((ushort)top);
        writer.Write((ushort)(right-left+1)); writer.Write((ushort)(bottom-top+1)); writer.Write((byte)0);
        Compress(left,top,right,bottom);
        (last,current)=(current,last); Written++;
    }
    void FlushBlock()
    {
        writer.Write((byte)used);
        if(used!=0) writer.Write(block,0,used);
        used=0;
    }
    void Code(int value,int size)
    {
        packed|=value<<bits; bits+=size;
        while(bits>=8)
        {
            block[used++]=(byte)packed;
            if(used==255) FlushBlock();
            packed>>=8; bits-=8;
        }
    }
    void Compress(int x0,int y0,int x1,int y1)
    {
        int depth=Depth, clear=1<<depth, next=clear+2, size=depth+1, prefix=-1;
        writer.Write((byte)depth);
        Array.Clear(dictionary,0,dictionary.Length);
        used=packed=bits=0; Code(clear,size);
        for(int y=y0;y<=y1;y++)
        for(int j=y*width+x0,end=y*width+x1;j<=end;j++)
        {
            int c=current[j];
            if(prefix<0) { prefix=c; continue; }
            int key=(prefix<<8)+c+1, slot=((prefix*503)^c)&8191;
            while(dictionary[slot]!=0 && dictionary[slot]!=key) slot=(slot+1)&8191;
            if(dictionary[slot]==key) { prefix=codes[slot]; continue; }
            Code(prefix,size);
            if(next==(1<<size) && size<12) size++;
            if(next<4096) { dictionary[slot]=key; codes[slot]=next++; }
            else
            {
                Code(clear,size); size=depth+1; next=clear+2;
                Array.Clear(dictionary,0,dictionary.Length);
            }
            prefix=c;
        }
        Code(prefix,size);
        if(next==(1<<size) && size<12) size++;
        Code(clear+1,size);
        if(bits>0) Code(0,8-bits);
        if(used>0) FlushBlock();
        FlushBlock();
    }
    public void Finish(long time)
    {
        if(Written==0) throw new InvalidOperationException(L.T("未錄到畫面。"));
        Delay(time); writer.Write((byte)59); writer.Flush();
    }
}
