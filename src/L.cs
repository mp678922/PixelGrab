using System.Globalization;
using System.Windows;

namespace PixelGrab;

internal static class L
{
    static readonly Dictionary<string,string[]> phrases = new(StringComparer.Ordinal);
    static readonly Dictionary<string,string> commands = new(StringComparer.Ordinal);
    static readonly HashSet<string> successes = new(StringComparer.Ordinal);
    internal static bool IsSuccess(string text) => successes.Contains(text);
    static int column;
    internal static string Language { get; private set; } = "zh-TW";

    static L()
    {
        using var stream = typeof(L).Assembly.GetManifestResourceStream("PixelGrab.Languages.tsv")!;
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is string line)
        {
            var fields = line.Replace("\\n","\n").Replace("\\s"," ").Split('\t');
            phrases.Add(fields[0], fields);
            if(fields[0].StartsWith("已",StringComparison.Ordinal) && fields[0].Length>1)
                successes.UnionWith(fields);
        }
        // Only command names participate in icon lookup, never arbitrary UI text.
        foreach (var key in new[] {
            "完成勾", "直拼", "橫拼", "批次另存", "暫停", "繼續", "停止", "取消",
            "插入檔案", "標註與裁切", "局部放大", "放大", "縮小", "適合視窗", "擷取單格", "保留選取",
            "刪除選取", "移到開頭", "移到結尾", "倒轉", "來回", "停留秒數", "調速", "選取",
            "截圖", "十宮格", "大圖", "畫筆", "螢光筆", "橡皮擦", "箭頭", "直線",
            "矩形", "橢圓", "文字", "編號", "遮蔽", "馬賽克", "模糊", "裁切",
            "復原", "重做", "調整尺寸", "辨識文字", "複製片段", "複製", "另存",
            "另存新檔", "編輯", "收藏", "分割", "剪輯", "完成", "完成標註",
            "順轉 90°", "游標", "聚光", "點擊", "不分類", "依程式", "依日期"
        })
            foreach(var label in phrases[key]) commands[label] = key;
        Use("auto");
    }

    internal static string Resolve(string? preference, string windows)
    {
        if (preference is "en" or "ja" or "zh-TW") return preference;
        return windows.Split('-')[0].ToLowerInvariant() switch { "zh"=>"zh-TW", "ja"=>"ja", _=>"en" };
    }

    internal static void Use(string? preference)
    {
        Language = Resolve(preference, CultureInfo.CurrentUICulture.Name);
        column = Language switch { "zh-TW"=>0, "ja"=>2, _=>1 };
        Captions();
    }

    internal static void Captions()
    {
        var app = Application.Current;
        if (app == null || !app.CheckAccess()) return;
        app.Resources["CaptionMin"] = T("最小化");
        app.Resources["CaptionMax"] = T("最大化");
        app.Resources["CaptionClose"] = T("關閉");
        app.Resources["CaptionRestore"] = T("還原");
    }

    internal static string Source(string command) => commands.TryGetValue(command,out var key) ? key : command;
    internal static string T(string key) => column != 0 && phrases.TryGetValue(key,out var fields) ? fields[column] : key;
    internal static string F(string key,params object?[] values) => string.Format(T(key),values);
}
