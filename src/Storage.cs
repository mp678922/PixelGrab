global using System;
global using System.IO;
global using System.Collections.Generic;
global using System.Linq;
global using System.Threading.Tasks;
global using F = System.Windows.Forms;
global using D = System.Drawing;
using System.Drawing;
using System.Drawing.Imaging;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Globalization;
using System.Windows.Media.Imaging;

namespace PixelGrab;

internal enum Mode { Region, Window, Screen, All, Free, Mark, Scroll, Ocr, Color, Video, Gif = 10, History, RepeatGif, PreciseGif }
internal sealed record Flow
{
    public bool Review { get; set; }
    public bool StartMask { get; set; }
    public static Flow Preset(int index) => index switch
    {
        0 => new(),
        1 => new() { Review = true },
        2 => new() { Save = true },
        3 => new() { Review = true, StartMask = true },
        _ => throw new ArgumentOutOfRangeException(nameof(index))
    };
    public Flow WithPreset(int index) => Preset(index) with { CaptureSound = CaptureSound, ShakeOnFocus = ShakeOnFocus, Reveal=Reveal, FocusAfterCapture=FocusAfterCapture,Notify=Notify };
    internal int Display
    {
        get=>Reveal?(FocusAfterCapture?2:1):Notify?0:3;
        set { Reveal=value==1 || value==2; FocusAfterCapture=value==2; Notify=value==0; }
    }
    public int PresetIndex() => Enumerable.Range(0,4).Where(i => this == WithPreset(i)).DefaultIfEmpty(4).First();
    public bool Copy { get; set; } = true;
    public bool Remember { get; set; } = true;
    public bool Reveal { get; set; } = true;
    public bool FocusAfterCapture { get; set; }
    public bool Save { get; set; }
    public bool Edit { get; set; }
    // Older profiles wrote Sound=false even when the setting was never touched.
    public bool CaptureSound { get; set; } = true;
    public bool ShakeOnFocus { get; set; } = true;
    public bool Notify { get; set; }
}

internal sealed class Preferences
{
    // Video remains readable only for old JSON dictionary keys. Preserve GIF/history IDs.
    public static readonly Mode[] Modes = Compat.Values<Mode>().Where(m => m != Mode.Video).ToArray();
    static readonly string[] Names = ["矩形截圖", "視窗截圖", "所在螢幕", "所有螢幕", "自由選取", "直接標註", "捲動長截圖", "辨識文字", "螢幕取色", "", "錄製 GIF", "顯示或隱藏歷史", "原地重錄 GIF", "精準錄製 GIF"];
    public static string Label(Mode m) => L.T(Names[(int)m]);
    public Dictionary<Mode, string> Keys { get; set; } = new() { [Mode.Region] = "Ctrl+Shift+A", [Mode.History] = "Ctrl+Shift+X", [Mode.Gif]="Alt+PrintScreen", [Mode.RepeatGif]="Ctrl+Alt+PrintScreen" };
    public bool GifDefaults { get; set; } = true;
    public Dictionary<Mode, Flow> Actions { get; set; } = [];
    public Flow For(Mode m) => Actions.TryGetValue(m, out var flow) ? flow : Actions[m] = new();
    public string Folder { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "PixelGrab");
    public string Pattern { get; set; } = "PixelGrab_{yyyyMMdd}_{HHmmss}_{index}";
    public string Language { get; set; } = "auto";
    public string Organize { get; set; } = "不分類";
    public int Quality { get; set; } = 93;
    public string Format { get; set; } = "PNG";
    public RecordingOptions Recording { get; set; } = new();
    public bool SaveOcr { get; set; }
    public int ColorFormat { get; set; }
    public bool Pointer { get; set; }
    public int OtherDisplay {get;set;}=1;
    public int Seconds {get;set;}=3;
    public int Corner {get;set;}
    public bool PrivateTips {get;set;}
    public bool HidePins {get;set;}
    public int UpdateMode {get;set;} // 0 notify, 1 idle, 2 manual
    public bool PauseTips {get;set;}=true;
    public bool GroupTips {get;set;}=true;
    public int TipsSeen {get;set;}
    internal int ResultDisplay=>OtherDisplay<0?For(Mode.Region).Display:OtherDisplay;
    internal static Preferences Fresh()
    {
        var next=new Preferences {OtherDisplay=-1};
        foreach(var m in Modes.Where(m=>m<=Mode.Scroll)) next.For(m).Display=0;
        return next;
    }
    public bool Dodge { get; set; }
    public bool MergeCopies { get; set; } = true;
    public bool Topmost { get; set; }
    public bool Precise { get; set; }
    public bool Magnifier { get; set; }
    public bool TrayHintSeen { get; set; }
    public bool Compact { get; set; }
    public PixelColor PixelColor { get; set; } = PixelColor.Matcha;
    public bool AutoCopyEdits { get; set; }
    public int Opacity { get; set; } = 100;
    public int Delay { get; set; }
    public int Columns { get; set; } = 5;
    public int? X { get; set; }
    public int? Y { get; set; }
    public double Width { get; set; } = 548;
    public double Height { get; set; } = 422;
    public double PreviewHeight { get; set; } = 422;
    public double CompactHeight { get; set; } = 240;
    public Preferences Clone() => JsonSerializer.Deserialize<Preferences>(JsonSerializer.Serialize(this))!;
}

internal sealed class Storage(string root)
{
    public event Action? VersionAdded;
    public Action<string,D.Bitmap>? Recognized;
    readonly Dictionary<string,string> families=new(StringComparer.OrdinalIgnoreCase);
    bool loadedFamilies;
    string FamilyFile=>Path.Combine(Root,"versions.txt");
    internal string Family(string path)
    {
        if(!loadedFamilies)
        {
            loadedFamilies=true;
            if(File.Exists(FamilyFile))
                foreach(var line in File.ReadAllLines(FamilyFile))
                {
                    var pair=line.Split('|');
                    if(pair.Length==2) families[pair[0]]=pair[1];
                }
        }
        var name=Path.GetFileName(path);
        return families.TryGetValue(name,out var family)?family:name;
    }
    public string AddVersion(Bitmap image,string? parent=null)
    {
        var file=Add(image);
        if(parent!=null)
        {
            var family=Family(parent);
            families[Path.GetFileName(file)]=family;
            var active=History().Select(Path.GetFileName).ToArray();
            foreach(var key in families.Keys.Except(active).ToArray()) families.Remove(key);
            File.WriteAllLines(FamilyFile+".tmp",families.Select(k=>k.Key+"|"+k.Value));
            Compat.Move(FamilyFile+".tmp",FamilyFile);
        }
        VersionAdded?.Invoke(); return file;
    }
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    public static readonly string DefaultRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PixelGrab");
    public readonly string Root = root;
    internal bool FirstRun => !File.Exists(SettingsPath) && !File.Exists(Path.Combine(Root, "print-screen.json")) && !Directory.Exists(Cache);
    string SettingsPath => Path.Combine(Root, "settings.json");
    // Dialogs can hold an older preferences snapshot. Keep editor defaults independent.
    string StylePath => Path.Combine(Root, "text-style.json");
    public TextStyle ReadTextStyle()
    {
        try
        {
            if (File.Exists(StylePath))
                return (JsonSerializer.Deserialize<TextStyle>(File.ReadAllText(StylePath)) ?? new()).Normalize();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) { }
        return new TextStyle().Normalize();
    }
    public void WriteTextStyle(TextStyle style)
    {
        Directory.CreateDirectory(Root);
        File.WriteAllText(StylePath + ".tmp", JsonSerializer.Serialize(style.Normalize(), Json));
        Compat.Move(StylePath + ".tmp", StylePath);
    }
    string ToolsPath => Path.Combine(Root, "tool-styles.json");
    public Dictionary<Tool,ToolStyle> ReadTools()
    {
        try
        {
            if (!File.Exists(ToolsPath)) return [];
            var values = JsonSerializer.Deserialize<Dictionary<Tool,ToolStyle>>(File.ReadAllText(ToolsPath));
            return values?.Where(kv => Compat.Defined(kv.Key) && kv.Value != null)
                .ToDictionary(kv => kv.Key, kv => kv.Value.Normalize()) ?? [];
        }
        catch (Exception e) when (e is JsonException or UnauthorizedAccessException or IOException) { return []; }
    }
    public void WriteTools(Dictionary<Tool,ToolStyle> styles)
    {
        Directory.CreateDirectory(Root);
        File.WriteAllText(ToolsPath + ".tmp",JsonSerializer.Serialize(styles,Json));
        Compat.Move(ToolsPath + ".tmp",ToolsPath);
    }
    string Cache => Path.Combine(Root, "history");
    public Preferences Read()
    {
        if (!File.Exists(SettingsPath)) return FirstRun?Preferences.Fresh():new();
        try
        {
            var p = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(SettingsPath)) ?? new();
            if (p.Columns is not (2 or 5)) p.Columns = 5;
            if (!Compat.Defined(p.PixelColor)) p.PixelColor = PixelColor.Matcha;
            p.Seconds=Compat.Clamp(p.Seconds,2,10);
            p.Corner=Compat.Clamp(p.Corner,0,4);
            p.OtherDisplay=Compat.Clamp(p.OtherDisplay,-1,3);
            p.Opacity = Compat.Clamp(p.Opacity, 40, 100);
            p.Delay = Compat.Clamp(p.Delay, 0, 15);
            p.Width = Compat.Clamp(p.Width, 340, 2000);
            p.Height = Compat.Clamp(p.Height, 215, 1400);
            p.Recording ??= new(); p.ColorFormat = Compat.Clamp(p.ColorFormat,0,7);
            p.Keys ??= []; p.Actions ??= [];
            // Older settings wrote blank fields for every unassigned command.
            if(!p.Keys.ContainsKey(Mode.RepeatGif))
            {
                if(string.IsNullOrWhiteSpace(p.Keys.GetValueOrDefault(Mode.Gif,""))) p.Keys[Mode.Gif]="Alt+PrintScreen";
                p.Keys[Mode.RepeatGif]="Ctrl+Alt+PrintScreen";
            }
            p.Keys.Remove(Mode.Video); p.Actions.Remove(Mode.Video);
            return p;
        }
        catch (JsonException) { File.Move(SettingsPath, SettingsPath + "." + Guid.NewGuid() + ".bad"); return new(); }
    }
    public void Write(Preferences p)
    {
        Directory.CreateDirectory(Root);
        File.WriteAllText(SettingsPath + ".tmp", JsonSerializer.Serialize(p, Json));
        Compat.Move(SettingsPath + ".tmp", SettingsPath);
    }
    public string[] History()
    {
        Directory.CreateDirectory(Cache);
        return Directory.GetFiles(Cache, "pg-*.png")
            .Where(path => Regex.IsMatch(Path.GetFileName(path), @"^pg-[0-9]{19}\.png$"))
            .OrderByDescending(x => x, StringComparer.Ordinal).ToArray();
    }
    static bool Identical(string first,string second)
    {
        using var a=File.OpenRead(first);
        using var b=File.OpenRead(second);
        if(a.Length!=b.Length)return false;
        var x=new byte[16384];var y=new byte[x.Length];
        int n;
        while((n=a.Read(x,0,x.Length))>0)
            if(b.Read(y,0,n)!=n || !x.AsSpan(0,n).SequenceEqual(y.AsSpan(0,n)))return false;
        return true;
    }
    public string Add(Bitmap image,bool merge=false)
    {
        var entries = History();
        long id = DateTime.UtcNow.Ticks;
        if (entries.Length > 0 && long.TryParse(Path.GetFileNameWithoutExtension(entries[0]).Substring(3), out long latest))
            id = Math.Max(id, latest + 1);
        string file = Path.Combine(Cache, $"pg-{id:D19}.png");
        try
        {
            image.Save(file + ".tmp", ImageFormat.Png);
            File.Move(file + ".tmp", file);
        }
        finally { File.Delete(file + ".tmp"); }
        if(merge && entries.Length>0)
        {
            var prev=entries[0];
            try
            {
                var family=Family(prev);
                if(family==Path.GetFileName(prev) && !families.ContainsValue(family) && Identical(file,prev))
                {
                    File.Delete(prev); entries=entries.Skip(1).ToArray();
                }
            }
            catch(IOException) { /* A thumbnail may still be in use. Keep both. */ }
        }
        foreach (var old in entries.Skip(9)) File.Delete(old);
        return file;
    }
    public static Bitmap Open(string path)
    {
        using var src = new Bitmap(path);
        return new Bitmap(src);
    }
    public static BitmapImage Thumb(string file, int width,int maxHeight=480)
    {
        using var stream = File.OpenRead(file);
        var frame = BitmapFrame.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
        int thumbWidth = Compat.Clamp(maxHeight * frame.PixelWidth / Math.Max(1, frame.PixelHeight), 1, Math.Min(frame.PixelWidth, width));
        stream.Position = 0;
        var source = new BitmapImage();
        source.BeginInit(); source.StreamSource = stream; source.CacheOption = BitmapCacheOption.OnLoad;
        source.DecodePixelWidth = thumbWidth; source.EndInit(); source.Freeze(); return source;
    }
    public static string Clean(string input)
    {
        var value = string.Concat(input.Trim().Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).TrimEnd('.', ' ');
        if (value.Length == 0) return "PixelGrab";
        if (Regex.IsMatch(value, @"^(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])(\.|$)", RegexOptions.IgnoreCase)) value = "_" + value;
        return value.Substring(0, Math.Min(value.Length, 155));
    }
    public static string Name(Preferences p, string app, Mode mode, DateTime time, int index)
    {
        var name = p.Pattern.Replace("{app}", Clean(app)).Replace("{mode}", Preferences.Label(mode)).Replace("{index}", index.ToString("D3"));
        return Clean(Regex.Replace(name, @"\{([yMdHhmsf_-]{1,32})\}", m => time.ToString(m.Groups[1].Value, CultureInfo.InvariantCulture)));
    }
    public static string ExportFolder(Preferences p, string app, DateTime time)
    {
        if (!Compat.FullPath(p.Folder)) throw new IOException(L.T("請選擇完整的輸出資料夾路徑"));
        return Path.Combine(p.Folder, p.Organize switch { "依日期" => time.ToString("yyyy-MM-dd"), "依程式" => Clean(app), _ => "" });
    }
    public static string Export(Preferences p, string app, Mode mode, string ext, Action<Stream> writer,Action<string>? canceled=null)
    {
        var now = DateTime.Now;
        var folder = ExportFolder(p, app, now); Directory.CreateDirectory(folder);
        string tmp = Path.Combine(folder, Guid.NewGuid() + ".tmp");
        try
        {
            using (var output = File.Open(tmp, FileMode.CreateNew, FileAccess.Write)) writer(output);
            for (int i = 1; i <= 99999; i++)
            {
                string suffix = i == 1 || p.Pattern.Contains("{index}") ? "" : $"_{i:000}";
                var file = Path.Combine(folder, Name(p, app, mode, now, i) + suffix + "." + ext);
                try { File.Move(tmp, file); return file; }
                catch (IOException) when (File.Exists(file)) { }
            }
            throw new IOException(L.T("同名檔案過多，請調整檔名範本。"));
        }
        catch(OperationCanceledException) {canceled?.Invoke(tmp);throw;}
        finally { File.Delete(tmp); }
    }
    public static void Encode(Bitmap image, Stream dst, string ext, int quality)
    {
        if (ext.ToLowerInvariant() is "jpg" or "jpeg")
        {
            using var args = new EncoderParameters(1);
            args.Param[0] = new EncoderParameter(Encoder.Quality, (long)Compat.Clamp(quality, 1, 100));
            image.Save(dst, ImageCodecInfo.GetImageEncoders().Single(x => x.FormatID == ImageFormat.Jpeg.Guid), args);
        }
        else image.Save(dst, ext.Equals("bmp", StringComparison.OrdinalIgnoreCase) ? ImageFormat.Bmp : ImageFormat.Png);
    }
}
