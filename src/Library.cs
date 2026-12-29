using System.Text.Json;
using System.Globalization;
using System.Text.RegularExpressions;

namespace PixelGrab;

internal enum Kind { All, Photo, Gif, Color, Text, Stars }
internal sealed record Entry(Kind Kind,long Stamp,string Value)
{
    public string Value { get; set; }=Value;
    public int Versions {get;init;}
    public string[]? Palette {get;init;}
    public bool Star { get; init; }
    public string? Original { get; init; }
    public string? Group { get; init; }
    public MouseSample[]? Pointer { get; init; }
    public string? Snip { get; init; }
    public static Entry Photo(string file) => new(Kind.Photo,long.Parse(Path.GetFileNameWithoutExtension(file).Substring(3)),file);
    public string Label => Kind switch { Kind.Color=>L.T("色票"),Kind.Gif=>"GIF",Kind.Text=>L.T("文字"),_=>L.T("圖片") };
}
internal sealed class Library(Storage store)
{
    readonly string file=Path.Combine(store.Root,"library.json");
    List<Entry>? cache;
    List<Entry> Items
    {
        get
        {
            if(cache==null)
            {
                try { cache=File.Exists(file)?JsonSerializer.Deserialize<List<Entry>>(File.ReadAllText(file))??[]:[]; }
                catch(JsonException) { File.Move(file,file+"."+Guid.NewGuid()+".bad"); cache=[]; }
            }
            return cache;
        }
    }
    static int Max(Kind k)=>k==Kind.Color?30:10;
    internal Entry Add(Kind kind,string value,bool saveText,MouseSample[]? pointer=null,string? snip=null,bool defer=false,string[]? palette=null)
    {
        long id=Math.Max(DateTime.UtcNow.Ticks,Items.Select(e=>e.Stamp).DefaultIfEmpty().Max()+1);
        var item=new Entry(kind,id,value) { Original=kind==Kind.Text?value:null,Pointer=pointer,Snip=snip,Palette=palette };
        if(kind==Kind.Text) Items.RemoveAll(e=>!e.Star && e.Kind==kind && e.Value==value && e.Original==value);
        if(kind==Kind.Color && palette==null) Items.RemoveAll(e=>!e.Star && e.Kind==kind && e.Palette==null && e.Value==value);
        if(kind==Kind.Gif) Items.RemoveAll(e=>e.Kind==kind && !e.Star && string.Equals(e.Value,value,StringComparison.OrdinalIgnoreCase));
        Items.Add(item);
        var expired=Items.Where(e=>e.Kind==kind && !e.Star).OrderByDescending(e=>e.Stamp).Skip(Max(kind)).ToArray();
        foreach(var old in expired) Items.Remove(old);
        if(!defer && (kind!=Kind.Text || saveText)) Save(saveText);
        return item;
    }
    public void Save(bool saveText)
    {
        Directory.CreateDirectory(store.Root);
        using(var f=File.Create(file+".tmp")) JsonSerializer.Serialize(f,Items.Where(e=>e.Kind!=Kind.Text || saveText || e.Star).ToArray());
        Compat.Move(file+".tmp",file);
    }
    public bool Reinsert(Entry item,bool saveText)
    {
        if(Items.Count(e=>!e.Star && e.Kind==item.Kind)>=Max(item.Kind))return false;
        Items.Add(item);
        try {Save(saveText);return true;}catch{Items.Remove(item);throw;}
    }
    public void Update(Entry before, Entry? after,bool saveText)
    {
        int i=Items.IndexOf(before);
        if(i<0) return;
        if(after==null) Items.RemoveAt(i); else Items[i]=after;
        Save(saveText);
    }
    public void Favorite(Entry source,bool saveText,string? group=null)
    {
        if(source.Star)
        {
            Update(source,null,saveText);
            if(source.Kind==Kind.Photo && Regex.IsMatch(Path.GetFileName(source.Value),@"^pg-[0-9]{19}\.png$") &&
                Path.GetDirectoryName(source.Value)==Path.Combine(store.Root,"favorites")) File.Delete(source.Value);
            return;
        }
        var item=source with { Star=true,Group=group,Stamp=Math.Max(DateTime.UtcNow.Ticks,Items.Select(e=>e.Stamp).DefaultIfEmpty().Max()+1) };
        if(source.Kind==Kind.Photo)
        {
            string folder=Directory.CreateDirectory(Path.Combine(store.Root,"favorites")).FullName;
            string path=Path.Combine(folder,$"pg-{item.Stamp:D19}.png");
            File.Copy(source.Value,path); item=item with {Value=path};
        }
        if(!Items.Any(e=>e.Star && e.Kind==item.Kind && e.Value==item.Value && e.Group==group && (e.Palette??[]).SequenceEqual(item.Palette??[]))) Items.Add(item);
        Save(saveText);
    }
    public Entry[] List(Kind filter)
    {
        IEnumerable<Entry> data=Items.Where(e=>filter==Kind.Stars ? e.Star : !e.Star && (filter==Kind.All || e.Kind==filter));
        if(filter is Kind.All or Kind.Photo)
        {
            var photos=store.History().Take(10).Select(Entry.Photo);
            if(filter==Kind.All) photos=photos.GroupBy(x=>store.Family(x.Value)).Select(g=>g.First() with {Versions=g.Count()});
            data=data.Concat(photos);
        }
        return data.OrderByDescending(e=>e.Stamp).ToArray();
    }
}

internal static class Swatches
{
    internal static string[] Names=>["HEX",L.T("HEX 無 #"),"RGB","CSS RGB","HSL","HSV","ARGB","C#"];
    public static string Hex(D.Color c)=>$"#{c.R:X2}{c.G:X2}{c.B:X2}";
    public static string Format(D.Color c,int format)
    {
        string rgb=$"{c.R}, {c.G}, {c.B}";
        int hue=(int)Math.Round(c.GetHue())%360;
        double max=Math.Max(c.R,Math.Max(c.G,c.B)),min=Math.Min(c.R,Math.Min(c.G,c.B));
        return format switch
        {
            1=>Hex(c).Substring(1),2=>rgb,3=>"rgb("+rgb+")",
            4=>$"hsl({hue}, {Math.Round(c.GetSaturation()*100)}%, {Math.Round(c.GetBrightness()*100)}%)",
            5=>$"{hue}°, {(max==0?0:Math.Round(100*(max-min)/max))}%, {Math.Round(max*100/255)}%",
            6=>"#FF"+Hex(c).Substring(1),7=>"Color.FromArgb("+rgb+")",_=>Hex(c)
        };
    }
    public static string Clean(string text,int mode)=>mode switch
    {
        0=>Regex.Replace(text,@"[ \t]+"," ").Trim(),
        1=>Regex.Replace(text,@"\s*[\r\n]+\s*"," ").Trim(),
        2=>string.Join(Environment.NewLine,Regex.Split(text,@"\r?\n").Where(l=>!string.IsNullOrWhiteSpace(l))),
        _=>new string(text.Select(c=>c=='　'?' ':c>='！' && c<='～'?(char)(c-0xfee0):c).ToArray())
    };
}
