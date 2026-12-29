using System.Drawing;
using System.Drawing.Imaging;

namespace PixelGrab;

// Index offsets, not decoded images. Rebuild a single GIF patch for the Windows
// decoder, then composite it on the logical canvas using the preceding disposal.
internal sealed class GifSource : IDisposable
{
    record Patch(long Start, int Bytes, Rectangle Area, byte Flags, byte Transparent, int Delay);
    readonly List<Patch> frames = [];
    readonly FileStream file;
    readonly MemoryStream packet = new();
    byte[] head = [];
    Bitmap? canvas, restore;
    int current = -1;
    readonly Dictionary<int,long> checkpoints=[];
    FileStream? scratch;
    // Cold seeks in imported delta-only GIFs need a composited base. Save at
    // most 96 MiB in a private delete-on-close file, never all decoded frames.
    void Checkpoint(int i)
    {
        if(Count<160 || i%64!=0 || checkpoints.ContainsKey(i) || Size.Width*Size.Height>4000000 ||
            (scratch?.Length??0)>=96000000 || ((frames[i].Flags>>2)&7)==3 ||
            (frames[i].Area.Size==Size && (frames[i].Flags&1)==0)) return;
        try
        {
            scratch??=new FileStream(Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".tmp"),FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,4096,FileOptions.DeleteOnClose);
            using var ms=new MemoryStream();
            canvas!.Save(ms,ImageFormat.Png);
            long offset=scratch.Length;
            if(offset+ms.Length+4>96000000)return;
            scratch.Position=offset; scratch.Write(BitConverter.GetBytes((int)ms.Length),0,4);
            scratch.Write(ms.GetBuffer(),0,(int)ms.Length);
            checkpoints[i]=offset;
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.ExternalException) { }
    }
    void Reset(int prior)
    {
        restore?.Dispose();restore=null;
        canvas?.Dispose();canvas=new Bitmap(Size.Width,Size.Height);current=prior;
    }
    public Size Size { get; private set; }
    public int Count => frames.Count;
    public int Delay(int index) => frames[index].Delay;
    public int Duration { get; private set; }
    public int Loops { get; private set; } = 1;
    public GifSource(string path)
    {
        file = new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read | FileShare.Delete);
        try { Index(); } catch { Dispose(); throw; }
    }
    static InvalidDataException Invalid() => new(L.T("GIF 格式損壞或尺寸過大。"));
    void Index()
    {
        using var r = new BinaryReader(file,System.Text.Encoding.ASCII,true);
        int Word() => r.ReadUInt16();
        void Skip(int bytes) { if (file.Position + bytes > file.Length) throw Invalid(); file.Position += bytes; }
        void Palette(int flags) { if ((flags & 128)!=0) Skip(6 << (flags & 7)); }
        if (new string(r.ReadChars(6)) is not ("GIF89a" or "GIF87a")) throw Invalid();
        int w = Word(), h = Word();
        if (w*h == 0 || (long)w*h > 20000000) throw Invalid();
        Size = new Size(w,h);
        int packed = r.ReadByte(); Skip(2); Palette(packed);
        int prefix = (int)file.Position; file.Position = 0; head = r.ReadBytes(prefix);
        head[4] = (byte)'9';
        byte flags=0, trans=0;
        int delay=100;
        while (file.Position < file.Length)
        {
            byte tag = r.ReadByte();
            if (tag == 0x3b) break;
            if (tag == 0) continue;
            if (tag == 0x21)
            {
                byte type = r.ReadByte();
                if (type == 0xf9)
                {
                    if (r.ReadByte()!=4) throw Invalid();
                    flags=r.ReadByte(); delay=Word()*10; trans=r.ReadByte();
                    if (r.ReadByte()!=0) throw Invalid();
                    continue;
                }
                bool loop=false;
                for (int n; (n=r.ReadByte())!=0;)
                {
                    if (type==255 && n==11) loop = new string(r.ReadChars(n)) is "NETSCAPE2.0" or "ANIMEXTS1.0";
                    else if (loop && n==3) {int id=r.ReadByte(), repeat=Word(); if(id==1) Loops=repeat==0 ? 0 : repeat+1; }
                    else Skip(n);
                }
                continue;
            }
            if (tag!=44 || Count>=120000) throw Invalid();
            long start=file.Position-1;
            var rect=new Rectangle(Word(),Word(),Word(),Word());
            if (rect.Width==0 || rect.Height==0 || rect.Right>w || rect.Bottom>h) throw Invalid();
            Palette(r.ReadByte()); Skip(1);
            for (int n; (n=r.ReadByte())!=0;) Skip(n);
            if (file.Position-start > 64000000) throw Invalid();
            int ms=delay==0 ? 100 : Math.Max(20,delay);
            frames.Add(new(start,(int)(file.Position-start),rect,flags,trans,ms));
            Duration=checked(Duration+ms);
            flags=trans=0; delay=100;
        }
        if (Count==0) throw Invalid();
    }
    void Draw(int i)
    {
        var p=frames[i];
        if (i>0 && current==i-1)
        {
            var prev=frames[i-1];
            int dispose=(prev.Flags>>2)&7;
            if (dispose==3 && restore!=null) { canvas!.Dispose(); canvas=restore; restore=null; }
            else if (dispose==2)
            {
                using var clear=Graphics.FromImage(canvas!);
                clear.CompositingMode=D.Drawing2D.CompositingMode.SourceCopy;
                clear.FillRectangle(Brushes.Transparent,prev.Area);
            }
        }
        restore?.Dispose(); restore=((p.Flags>>2)&7)==3 ? (Bitmap)canvas!.Clone() : null;
        packet.SetLength(0);
        packet.Write(head,0,head.Length);
        byte[] gce=[33,249,4,(byte)(p.Flags & 1),10,0,p.Transparent,0];
        packet.Write(gce,0,gce.Length);
        int at=(int)packet.Length;
        packet.SetLength(at+p.Bytes+1);
        var data=packet.GetBuffer();
        file.Position=p.Start;
        for(int read=0;read<p.Bytes;)
        {
            int n=file.Read(data,at+read,p.Bytes-read);
            if(n==0) throw Invalid();
            read+=n;
        }
        data[at+p.Bytes]=59;
        Buffer.BlockCopy(data,at+5,data,6,4);
        Array.Clear(data,at+1,4);
        packet.Position=0;
        using var patch=new Bitmap(packet);
        using var g=Graphics.FromImage(canvas!);
        g.DrawImageUnscaled(patch,p.Area.Location);
        current=i;
    }
    public Bitmap Frame(int index)
    {
        if (index<0 || index>=Count) throw new ArgumentOutOfRangeException(nameof(index));
        if (current>index || canvas==null) Reset(-1);
        if(index-current>1)
        {
            for(int i=index;i>current;i--)
            {
                if(frames[i].Area.Size==Size && (frames[i].Flags & 1)==0 && ((frames[i].Flags>>2)&7)!=3)
                { Reset(i-1);break; }
                if(checkpoints.TryGetValue(i,out var offset))
                {
                    scratch!.Position=offset;
                    using var reader=new BinaryReader(scratch,System.Text.Encoding.ASCII,true);
                    using var ms=new MemoryStream(reader.ReadBytes(reader.ReadInt32()));
                    using var key=new Bitmap(ms);
                    Reset(i);
                    using var g=Graphics.FromImage(canvas!);
                    g.DrawImageUnscaled(key,0,0);
                    break;
                }
            }
        }
        while (current<index) { Draw(current+1); Checkpoint(current); }
        return (Bitmap)canvas!.Clone();
    }
    public void Dispose() { scratch?.Dispose(); file.Dispose(); packet.Dispose(); canvas?.Dispose(); restore?.Dispose(); }
}
