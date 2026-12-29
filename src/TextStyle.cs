using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Markup;
using System.Text.Json.Serialization;

namespace PixelGrab;

internal sealed record TextStyle
{
    public const string DefaultFamily = "Microsoft JhengHei UI";
    public string Family { get; init; } = DefaultFamily;
    public int Size { get; init; } = 21;
    public int FillArgb { get; init; } = D.Color.FromArgb(226, 58, 66).ToArgb();
    public bool Outline { get; init; }
    public int StrokeWidth { get; init; } = 2;
    public int StrokeArgb { get; init; } = D.Color.White.ToArgb();
    [JsonIgnore] public D.Color Fill => D.Color.FromArgb(FillArgb | unchecked((int)0xff000000));
    [JsonIgnore] public D.Color Stroke => D.Color.FromArgb(StrokeArgb | unchecked((int)0xff000000));
    [JsonIgnore] public int Padding => (Outline ? StrokeWidth : 0) + 1;

    public sealed record Choice(string Id, string Name, FontFamily Font);
    static readonly Lazy<Choice[]> installed = new(() =>
    {
        var tw = XmlLanguage.GetLanguage("zh-TW");
        var hant = XmlLanguage.GetLanguage("zh-Hant");
        return Fonts.SystemFontFamilies.Where(f => !string.IsNullOrEmpty(f.Source))
            .Select(f => new Choice(f.Source,
                f.FamilyNames.TryGetValue(tw, out string? a) ? a :
                f.FamilyNames.TryGetValue(hant, out string? b) ? b : f.Source, f))
            .GroupBy(f => f.Id, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
            .OrderBy(f => f.Id == DefaultFamily ? 0 : 1).ThenBy(f => f.Name).ToArray();
    });
    public static IReadOnlyList<Choice> Families => installed.Value;
    [JsonIgnore] public Choice Face => Families.FirstOrDefault(f => f.Id == Family) ?? Families[0];
    public TextStyle Normalize() => this with
    {
        Family = Face.Id, Size = Compat.Clamp(Size, 8, 200), StrokeWidth = Compat.Clamp(StrokeWidth, 1, 12),
        FillArgb = Fill.ToArgb(), StrokeArgb = Stroke.ToArgb()
    };
    public static TextStyle FromLegacy(int width, D.Color color) => new() { Size = 13 + 2 * width, FillArgb = color.ToArgb() };

    FormattedText Layout(string value) => new(value, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
        new Typeface(Face.Font, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
        Size, Brushes.Black, 1.0);
    public D.Size Measure(string value)
    {
        var text = Layout(value);
        return new((int)Math.Ceiling(text.WidthIncludingTrailingWhitespace) + Padding * 2,
                   (int)Math.Ceiling(text.Height) + Padding * 2);
    }
    public void Draw(D.Graphics graphics, string value, D.Point origin)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        var geometry = Layout(value).BuildGeometry(new Point(origin.X + Padding, origin.Y + Padding));
        using var path = EditorIcons.ToPath(geometry);
        if (path.PointCount == 0) return;
        if (Outline)
        {
            // Stroke first, then fill to keep the interior of each glyph intact.
            using var pen = new D.Pen(Stroke, StrokeWidth * 2) { LineJoin = D.Drawing2D.LineJoin.Round };
            graphics.DrawPath(pen, path);
        }
        using var ink = new D.SolidBrush(Fill);
        graphics.FillPath(ink, path);
    }
}
