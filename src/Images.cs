using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Windows.Media.Ocr;
using Windows.Graphics.Imaging;
using BitmapDecoderWin = Windows.Graphics.Imaging.BitmapDecoder;
using Windows.Storage.Streams;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Windows.Media.Imaging;
using System.Windows.Interop;

namespace PixelGrab;

internal enum Tool { Pen, Highlight, Eraser, Arrow, Line, Box, Ellipse, Text, Number, Mask, Pixelate, Blur, Crop, Party }
internal static class Images
{

    public static BitmapSource Source(Bitmap image)
    {
        var data = image.LockBits(new Rectangle(Point.Empty, image.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var result = BitmapSource.Create(image.Width, image.Height, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, data.Scan0, data.Stride * data.Height, data.Stride);
            result.Freeze(); return result;
        }
        finally { image.UnlockBits(data); }
    }
    static OcrEngine TextEngine()
    {
        var langs = OcrEngine.AvailableRecognizerLanguages;
        var lang = langs.FirstOrDefault(l => l.LanguageTag.StartsWith("zh-Hant") || l.LanguageTag.StartsWith("zh-TW"));
        return (lang == null ? OcrEngine.TryCreateFromUserProfileLanguages() : OcrEngine.TryCreateFromLanguage(lang))
            ?? (langs.Count > 0 ? OcrEngine.TryCreateFromLanguage(langs[0]) : null)
            ?? throw new InvalidOperationException(L.T("找不到 Windows 文字辨識語言。請在語言選項安裝繁體中文或英文 OCR。"));
    }
    static string CleanText(string text)=>Regex.Replace(text,@"(?<=[\u3400-\u9fff]) +(?=[\u3400-\u9fff])","");
    public static async Task<string> ReadText(Bitmap image)
    {
        var engine=TextEngine();
        using var stream = new InMemoryRandomAccessStream();
        using (var encoded = new MemoryStream())
        {
            image.Save(encoded, ImageFormat.Png);
            await stream.WriteAsync(encoded.ToArray().AsBuffer());
        }
        stream.Seek(0);
        var decoder = await BitmapDecoderWin.CreateAsync(stream);
        double scale = Math.Min(1d, OcrEngine.MaxImageDimension / (double)Math.Max(image.Width, image.Height));
        var size = new BitmapTransform { ScaledWidth = (uint)Math.Max(1, image.Width * scale), ScaledHeight = (uint)Math.Max(1, image.Height * scale) };
        using var bitmap = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, size, ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
        var result = await engine.RecognizeAsync(bitmap);
        return string.Join(Environment.NewLine,result.Lines.Select(l=>CleanText(l.Text)));
    }
    internal sealed record TextArea(System.Windows.Rect Box,string Text);
    internal sealed record Scan(int Width,int Height,double Angle,TextArea[] Areas);
    internal static async Task<Scan> ScanPhoto(string file)
    {
        var engine=TextEngine();
        using var input=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete);
        using var stream=input.AsRandomAccessStream();
        var decoder=await BitmapDecoderWin.CreateAsync(stream);
        double factor=Math.Min(1d,Math.Min(3200,OcrEngine.MaxImageDimension)/(double)Math.Max(decoder.PixelWidth,decoder.PixelHeight));
        factor=Math.Min(factor,Math.Sqrt(4500000d/decoder.PixelWidth/decoder.PixelHeight));
        var size=new BitmapTransform {ScaledWidth=(uint)Math.Max(1,decoder.PixelWidth*factor),ScaledHeight=(uint)Math.Max(1,decoder.PixelHeight*factor)};
        using var bmp=await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8,BitmapAlphaMode.Premultiplied,size,ExifOrientationMode.IgnoreExifOrientation,ColorManagementMode.DoNotColorManage);
        var result=await engine.RecognizeAsync(bmp);
        var areas=new List<TextArea>();
        foreach(var line in result.Lines)
        {
            var box=System.Windows.Rect.Empty;
            var words=new List<string>();
            bool split=false;
            void Finish()
            {
                if(box.IsEmpty)return;
                string text=CleanText(split?string.Join(" ",words):line.Text).Trim();
                if(text.Length>0)areas.Add(new(box,text));
                box=System.Windows.Rect.Empty;words.Clear();
            }
            foreach(var word in line.Words)
            {
                var b=word.BoundingRect;
                if(!box.IsEmpty && b.X-box.Right>Math.Max(b.Height,box.Height)*1.6){split=true;Finish();}
                box.Union(new System.Windows.Rect(b.X,b.Y,b.Width,b.Height));
                words.Add(word.Text);
            }
            Finish();
        }
        return new(bmp.PixelWidth,bmp.PixelHeight,result.TextAngle??0,areas.ToArray());
    }
    public static Bitmap Resize(Bitmap src, Size size)
    {
        if (size.Width <= 0 || size.Height <= 0 || (long)size.Width * size.Height > 80000000) throw new ArgumentException(L.T("尺寸超出 8,000 萬像素限制"));
        var next = new Bitmap(size.Width, size.Height);
        using var g = Graphics.FromImage(next);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(src, new Rectangle(Point.Empty, size)); return next;
    }
    public static void Draw(Bitmap target, Bitmap original, Tool tool, IReadOnlyList<Point> points, Color color,
        int thickness, string text, int index, TextStyle? style = null, int feather = 0, bool filled = false)
    {
        var start = points[0]; var end = points[points.Count - 1]; var rect = Selection.Between(start, end);
        if (tool == Tool.Eraser)
        {
            Erase(target, original, points, Math.Max(12, thickness * 4));
            return;
        }
        if (tool is Tool.Pixelate or Tool.Blur)
        {
            if (rect.Width < 1 || rect.Height < 1) return;
            Filter(target, rect, tool == Tool.Pixelate ? Math.Max(9, thickness * 3) : Math.Max(4, thickness * 2),
                tool == Tool.Pixelate, feather); return;
        }
        using var g = Graphics.FromImage(target);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var brush = new SolidBrush(color);
        using var pen = new Pen(color, thickness) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        switch (tool)
        {
            case Tool.Pen:
            case Tool.Highlight:
                if (tool == Tool.Highlight) { pen.Color = Color.FromArgb(85, color); pen.Width = thickness * 4; }
                if (points.Count > 1) g.DrawLines(pen, points.ToArray());
                else
                {
                    using var dot = new SolidBrush(pen.Color);
                    g.FillEllipse(dot, start.X - pen.Width / 2, start.Y - pen.Width / 2, pen.Width, pen.Width);
                }
                break;
            case Tool.Arrow:
                using (var head = new AdjustableArrowCap(4, 5)) { pen.CustomEndCap = head; g.DrawLine(pen, start, end); }
                break;
            case Tool.Line: g.DrawLine(pen, start, end); break;
            case Tool.Box: if (filled) g.FillRectangle(brush, rect); g.DrawRectangle(pen, rect); break;
            case Tool.Ellipse: if (filled) g.FillEllipse(brush, rect); g.DrawEllipse(pen, rect); break;
            case Tool.Text:
                (style ?? TextStyle.FromLegacy(thickness, color)).Draw(g, text, start);
                break;
            case Tool.Number:
                int r = 12 + thickness;
                g.FillEllipse(brush, start.X - r, start.Y - r, 2 * r, 2 * r);
                using (var number = new Font("Segoe UI", r, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var align = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString(index.ToString(), number, color.GetBrightness() > .6 ? Brushes.Black : Brushes.White, start, align);
                break;
            case Tool.Mask: g.SmoothingMode = SmoothingMode.None; g.FillRectangle(brush, rect); break;
        }
    }
    // Use a binary coverage mask. Copy exact BGRA values at matching coordinates,
    // including alpha, without GDI+ blending a texture into the edge of the stroke.
    static void Erase(Bitmap target, Bitmap original, IReadOnlyList<Point> points, int width)
    {
        int r = width / 2;
        var area = Rectangle.FromLTRB(points.Min(p => p.X) - r - 1, points.Min(p => p.Y) - r - 1,
            points.Max(p => p.X) + r + 2, points.Max(p => p.Y) + r + 2);
        area.Intersect(new Rectangle(Point.Empty, target.Size));
        if (area.IsEmpty || ReferenceEquals(target, original)) return;
        using var mask = new Bitmap(area.Width, area.Height);
        using (var g = Graphics.FromImage(mask))
        using (var pen = new Pen(Color.White, width) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
        {
            g.SmoothingMode = SmoothingMode.None;
            g.TranslateTransform(-area.X, -area.Y);
            if (points.Count > 1) g.DrawLines(pen, points.ToArray());
            else g.FillEllipse(Brushes.White, points[0].X - r, points[0].Y - r, width, width);
        }
        var format = PixelFormat.Format32bppArgb;
        BitmapData? shape = null, src = null, dst = null;
        try
        {
            shape = mask.LockBits(new Rectangle(Point.Empty, area.Size), ImageLockMode.ReadOnly, format);
            src = original.LockBits(area, ImageLockMode.ReadOnly, format);
            dst = target.LockBits(area, ImageLockMode.ReadWrite, format);
            int[] row = new int[area.Width], clean = new int[area.Width];
            for (int y = 0; y < area.Height; y++)
            {
                Marshal.Copy(shape.Scan0 + y * shape.Stride, row, 0, row.Length);
                Marshal.Copy(src.Scan0 + y * src.Stride, clean, 0, clean.Length);
                for (int x = 0; x < row.Length;)
                {
                    if (row[x] == 0) { x++; continue; }
                    int left = x++;
                    while (x < row.Length && row[x] != 0) x++;
                    Marshal.Copy(clean, left, dst.Scan0 + y * dst.Stride + left * 4, x - left);
                }
            }
        }
        finally
        {
            if (dst != null) target.UnlockBits(dst);
            if (src != null) original.UnlockBits(src);
            if (shape != null) mask.UnlockBits(shape);
        }
    }
    // Block average for mosaic, separable sliding-window average for blur.
    static void Filter(Bitmap image, Rectangle rect, int radius, bool mosaic, int feather)
    {
        int w = rect.Width, h = rect.Height;
        var data = image.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        try
        {
            var a = new int[w * h];
            for (int y = 0; y < h; y++) Marshal.Copy(data.Scan0 + y * data.Stride, a, y * w, w);
            int mean(long red, long green, long blue, int n) => unchecked((int)0xff000000) | (int)(red / n) << 16 | (int)(green / n) << 8 | (int)(blue / n);
            if (mosaic)
            {
                for (int y = 0; y < h; y += radius) for (int x = 0; x < w; x += radius)
                {
                    int bw = Math.Min(radius, w - x), bh = Math.Min(radius, h - y);
                    long r = 0, g = 0, b = 0;
                    for (int j = 0; j < bh; j++) for (int i = 0; i < bw; i++)
                    {
                        int p = a[(y + j) * w + x + i]; r += p >> 16 & 255; g += p >> 8 & 255; b += p & 255;
                    }
                    int p2 = mean(r, g, b, bw * bh);
                    for (int j = 0; j < bh; j++) for (int i = 0; i < bw; i++) a[(y + j) * w + x + i] = p2;
                }
            }
            else
            {
                var buffer = new int[Math.Max(w, h)];
                void Pass(int offset, int stride, int length)
                {
                    long r = 0, g = 0, b = 0; int n = 0;
                    for (int i = -radius; i < length; i++)
                    {
                        if (i + radius < length) { int p = a[offset + (i + radius) * stride]; r += p >> 16 & 255; g += p >> 8 & 255; b += p & 255; n++; }
                        if (i > radius) { int p = a[offset + (i - radius - 1) * stride]; r -= p >> 16 & 255; g -= p >> 8 & 255; b -= p & 255; n--; }
                        if (i >= 0) buffer[i] = mean(r, g, b, n);
                    }
                    for (int i = 0; i < length; i++) a[offset + i * stride] = buffer[i];
                }
                for (int y = 0; y < h; y++) Pass(y * w, 1, w);
                for (int x = 0; x < w; x++) Pass(x, w, h);
            }
            // Crossfade into the unfiltered composite inside the selected area.
            // Limit the transition on small selections so the centre still gets full blur.
            int fade = Compat.Clamp(feather, 0, (Math.Min(w, h) - 1) / 2);
            var row = new int[w];
            for (int y = 0; y < h; y++)
            {
                var address = data.Scan0 + y * data.Stride;
                if (!mosaic)
                {
                    Marshal.Copy(address, row, 0, w);
                    int edgeY = Math.Min(y, h - 1 - y);
                    for (int x = 0; x < w; x++)
                    {
                        int i = y * w + x, old = row[x], filtered = a[i];
                        int d = Math.Min(edgeY, Math.Min(x, w - 1 - x));
                        if (d < fade)
                        {
                            double t = (double)d / fade;
                            t *= t * (3 - 2 * t);
                            int Mix(int shift) => (int)Math.Round(((old >> shift) & 255) * (1 - t) + ((filtered >> shift) & 255) * t);
                            filtered = (Mix(16) << 16) | (Mix(8) << 8) | Mix(0);
                        }
                        a[i] = (old & unchecked((int)0xff000000)) | (filtered & 0xffffff);
                    }
                }
                Marshal.Copy(a, y * w, address, w);
            }
        }
        finally { image.UnlockBits(data); }
    }
}
