using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PixelGrab;

// Numeric values are persisted in settings.json.
internal enum PixelColor { Grape, Berry, Matcha, Soda, Abyss, Neon, Ember, Lime }

internal sealed class ShelfSkin
{
    public static readonly ShelfSkin[] Pixels =
    [
        new("葡萄牛奶","6953CE","F1EAFF","FFD35A","9FEFDA","FFFCFF","241B48","FFF3C4"),
        new("草莓奶霜","B73B59","FFE1E5","FF96A6","FFE197","FFF7EF","4B1F32","FFF5DF"),
        new("抹茶布丁","486F48","E4EDC9","FFCB61","B3F0C4","FFFFEB","243B2A","FFE1A3"),
        new("海鹽蘇打","1763B8","E2EFFF","67E6EF","FFD46A","FAFEFF","102E54","F4F9FF"),
        new("深海冰藍","225588","1B2A43","65DAFF","FFCF73","344C6A","081122","DCF5FF"),
        new("霓虹莓果","812E9E","2D1B3C","FF81C2","79FFDC","4B325F","150921","FFE2F4"),
        new("黑糖琥珀","FF8838","342E30","FFBE46","91462D","514748","1D1617","FFE4BC"),
        new("掌機綠","9BCB54","1A2E27","B8EE6F","28634E","354D3E","091B13","EEFFC0")
    ];
    public static ShelfSkin Get(PixelColor color) => Pixels[Compat.Defined(color) ? (int)color : (int)PixelColor.Matcha];

    readonly string key;
    public string Name => L.T(key);
    public readonly SolidColorBrush Header, Paper, Primary, Capture, ButtonFace, Line, Cat;
    public readonly SolidColorBrush Text, Title, OnPrimary, OnCapture, Footer, Check;
    public readonly SolidColorBrush Muted, Accent, Danger;
    public const double Radius = 3;
    static SolidColorBrush Hex(string hex)
    {
        var b = (SolidColorBrush)UI.Brush("#" + hex);
        b.Freeze(); return b;
    }
    public static SolidColorBrush Mix(SolidColorBrush a, SolidColorBrush b, double part)
    {
        byte Blend(byte left, byte right) => (byte)Math.Round(left * (1 - part) + right * part);
        var x = a.Color; var y = b.Color;
        var brush = new SolidColorBrush(Color.FromRgb(Blend(x.R, y.R), Blend(x.G, y.G), Blend(x.B, y.B)));
        brush.Freeze(); return brush;
    }
    static double Light(SolidColorBrush b) => .2126 * b.Color.ScR + .7152 * b.Color.ScG + .0722 * b.Color.ScB;
    internal static double Ratio(SolidColorBrush a, SolidColorBrush b)
    {
        double x = Light(a) + .05, y = Light(b) + .05;
        return Math.Max(x, y) / Math.Min(x, y);
    }
    SolidColorBrush Ink(SolidColorBrush background) =>
        Ratio(background, Line) >= 4.5 ? Line : Ratio(background, Brushes.White) >= 4.5 ? Brushes.White : Brushes.Black;

    ShelfSkin(string name, string header, string paper, string primary, string capture, string button, string line, string cat)
    {
        key = name;
        Header = Hex(header); Paper = Hex(paper); Primary = Hex(primary); Capture = Hex(capture);
        ButtonFace = Hex(button); Line = Hex(line); Cat = Hex(cat);
        Text = Ink(Paper); Title = Ink(Header); OnPrimary = Ink(Primary); OnCapture = Ink(Capture);
        bool dark = Light(Paper) < .22;
        Footer = Mix(Paper, dark ? Brushes.Black : Line, .09);
        Check = Ratio(Header, Footer) >= 3 ? Header : Primary;
        bool Readable(SolidColorBrush b) => new[] { Paper, ButtonFace, Footer }.All(bg => Ratio(b, bg) >= 4.5);
        var subtle = Mix(Text, Paper, dark ? .22 : .16);
        Muted = Readable(subtle) ? subtle : Text;
        Accent = Readable(Header) ? Header : Readable(Primary) ? Primary : Text;
        Danger = dark ? Hex("FFBCB8") : Hex("952438");
    }

    public ContentControl Logo(double size)
    {
        var logo = new ContentControl
        {
            Width = size, Height = size, Focusable = false,
            Template = (ControlTemplate)Application.Current.FindResource("PixelCat")
        };
        logo.Resources["Cat"] = Cat;
        return logo;
    }
}
