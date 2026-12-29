using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Path = System.Windows.Shapes.Path;

namespace PixelGrab;

// The shelf, toolbar and on-screen annotations share the same 24-unit icon grid.
internal static class EditorIcons
{
    static string Data(string name) => L.Source(name) switch
    {
        "完成勾" => "M3,12 L9,18 L21,5",
        "直拼" => "M4,2 H20 V10 H4 Z M4,14 H20 V22 H4 Z",
        "橫拼" => "M2,4 H10 V20 H2 Z M14,4 H22 V20 H14 Z",
        "批次另存" => "M6,2 H21 V17 H6 Z M2,7 V21 H17 M10,2 V8 H17 V2 M10,17 V12 H17 V17",
        "暫停" => "M6,4 H9 V20 H6 Z M15,4 H18 V20 H15 Z",
        "繼續" => "M6,4 L20,12 L6,20 Z",
        "停止" => "M5,5 H19 V19 H5 Z",
        "取消" => "M5,5 L19,19 M5,19 L19,5",
        "插入檔案" => "M2,6 H9 L11,9 H22 V20 H2 Z M12,11 V18 M8,14.5 H16",
        "標註與裁切" => "M5,2 V19 H22 M2,5 H11 M19,14 V22 M9,12 L18,3 L21,6 L12,15 L8,16 Z",
        "局部放大" or "放大" => "M2,10 A8,8 0 1 0 18,10 A8,8 0 1 0 2,10 M16,16 L22,22 M6,10 H14 M10,6 V14",
        "縮小" => "M2,10 A8,8 0 1 0 18,10 A8,8 0 1 0 2,10 M16,16 L22,22 M6,10 H14",
        "適合視窗" => "M3,8 V3 H8 M16,3 H21 V8 M3,16 V21 H8 M16,21 H21 V16 M7,8 H17 V16 H7 Z",
        "擷取單格" => "M2,7 H7 L9,4 H15 L17,7 H22 V20 H2 Z M8,13 A4,4 0 1 0 16,13 A4,4 0 1 0 8,13",
        "保留選取" => "M7,3 H3 V21 H7 M17,3 H21 V21 H17 M7,12 L11,16 L17,8",
        "刪除選取" => "M3,6 H21 M9,6 V3 H15 V6 M5,6 L7,21 H17 L19,6 M10,10 V17 M14,10 V17",
        "移到開頭" => "M3,4 V20 M20,5 L8,12 L20,19 Z",
        "移到結尾" => "M21,4 V20 M4,5 L16,12 L4,19 Z",
        "倒轉" => "M8,3 L3,8 L8,13 M3,8 H15 A6,6 0 0 1 15,20 H9",
        "來回" => "M3,7 H21 L16,2 M21,17 H3 L8,22",
        "停留秒數" => "M2,12 A10,10 0 1 0 22,12 A10,10 0 1 0 2,12 M12,6 V12 L16,15",
        "調速" => "M3,18 A10,10 0 1 1 21,18 Z M12,15 L18,8 M6,12 H7 M12,6 V8",
        "選取" => "M4,3 L20,13 L13,14 L10,21 Z M13,14 L19,21",
        "截圖" => "M8,3 H3 V8 M16,3 H21 V8 M21,16 V21 H16 M8,21 H3 V16 M12,8 V16 M8,12 H16",
        "十宮格" => "M3,3 H10 V10 H3 Z M14,3 H21 V10 H14 Z M3,14 H10 V21 H3 Z M14,14 H21 V21 H14 Z",
        "大圖" => "M3,4 H21 V20 H3 Z M3,16 L9,10 L15,16 L18,13 L21,16",
        "畫筆" => "M4,15 L15,4 Q17,2 19,4 L20,5 Q22,7 20,9 L9,20 L3,21 Z M13,6 L18,11 M4,15 L9,20",
        "螢光筆" => "M3,21 H16 M7,14 L15,3 L21,8 L12,18 Z M7,14 L4,18 L9,18 L10,17 M10,10 L16,15",
        "橡皮擦" => "M3,13 L13,3 Q14,2 15,3 L21,9 Q22,10 21,11 L11,21 H9 L3,15 Q2,14 3,13 Z M8,8 L16,16 M11,21 H22",
        "箭頭" => "M4,20 L20,4 M8,4 H20 V16",
        "直線" => "M5,19 L19,5 M2,19 A3,3 0 1 0 8,19 A3,3 0 1 0 2,19 M16,5 A3,3 0 1 0 22,5 A3,3 0 1 0 16,5",
        "矩形" => "M3,5 H21 V19 H3 Z",
        "橢圓" => "M2,12 A10,8 0 1 0 22,12 A10,8 0 1 0 2,12",
        "文字" => "M4,8 V4 H20 V8 M12,4 V20 M8,20 H16",
        "編號" => "M2,12 A10,10 0 1 0 22,12 A10,10 0 1 0 2,12 M9,10 L12,7 V17 M9,17 H15",
        "遮蔽" => "M3,7 H21 V17 H3 Z M4,10 H20 M4,12 H20 M4,14 H20",
        "馬賽克" => "M3,3 H9 V9 H3 Z M15,3 H21 V9 H15 Z M9,9 H15 V15 H9 Z M3,15 H9 V21 H3 Z M15,15 H21 V21 H15 Z",
        "模糊" => "M12,2 C10,6 5,10 5,14 A7,7 0 1 0 19,14 C19,10 14,6 12,2 Z M9,14 Q9,17 12,18",
        "裁切" => "M6,2 V18 H22 M2,6 H18 V22",
        "復原" => "M9,4 L3,10 L9,16 M3,10 H14 Q21,10 21,17 V20",
        "重做" => "M15,4 L21,10 L15,16 M21,10 H10 Q3,10 3,17 V20",
        "順轉 90°" => "M20,3 V9 H14 M20,9 A8.5,8.5 0 1 0 20,16",
        "調整尺寸" => "M15,3 H21 V9 M21,3 L14,10 M3,15 V21 H9 M3,21 L10,14 M3,9 V3 H9 M21,15 V21 H15",
        "辨識文字" => "M3,8 V3 H8 M16,3 H21 V8 M21,16 V21 H16 M3,16 V21 H8 M7,9 H17 M12,9 V16",
        "複製片段" or "複製" or "再次複製" => "M8,8 H21 V21 H8 Z M16,5 V3 H3 V16 H5",
        "另存" or "另存新檔" => "M12,3 V15 M7,10 L12,15 L17,10 M3,15 V21 H21 V15",
        "編輯" or "編輯圖片" => "M10,4 H4 V20 H20 V14 M9,11 L18,2 L22,6 L13,15 L8,16 Z",
        "收藏" => "M12,2 L15,9 L22,9 L16,14 L18,21 L12,17 L6,21 L8,14 L2,9 L9,9 Z",
        "分割" or "剪輯" => "M5,4 A3,3 0 1 0 5,10 A3,3 0 1 0 5,4 M5,14 A3,3 0 1 0 5,20 A3,3 0 1 0 5,14 M7,9 L21,19 M7,15 L21,5",
        "完成" or "完成標註" => "M3,12 L9,18 L21,5",
        _ => throw new ArgumentOutOfRangeException(nameof(name))
    };

    internal static Viewbox Icon(string name, Control button, double size)
    {
        var path = new Path
        {
            Data = Geometry.Parse(Data(name)), StrokeThickness = 1.9, StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round
        };
        path.SetBinding(Path.StrokeProperty, new Binding("Foreground") { Source = button });
        var art = new Canvas { Width = 24, Height = 24 };
        art.Children.Add(path);
        return new Viewbox { Width = size, Height = size, Child = art };
    }

    internal static Button Compact(string name, Action action,string? hint=null,bool label=false)
    {
        var key=Button(name,action,false,hint);
        if(!label) ((StackPanel)key.Content).Children[1].Visibility=Visibility.Collapsed;
        key.Padding=new Thickness(6,3,6,3); key.MinHeight=29; key.Margin=new Thickness(2);
        System.Windows.Controls.ToolTipService.SetInitialShowDelay(key,260);
        return key;
    }

    public static Button Button(string name, Action click, bool primary = false, string? tip = null, bool vertical = false)
    {
        var button = UI.Btn("", click, primary, tip ?? name);
        System.Windows.Automation.AutomationProperties.SetName(button, name);
        var panel = new StackPanel { Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal };
        panel.Children.Add(Icon(name,button,vertical ? 22 : 17));
        panel.Children.Add(new TextBlock
        {
            Text = name, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
            Margin = vertical ? new Thickness(0, 3, 0, 0) : new Thickness(5, 0, 0, 0)
        });
        button.Content = panel;
        button.Padding = vertical ? new Thickness(1, 6, 1, 6) : new Thickness(8, 6, 8, 6);
        return button;
    }

    public static D.Drawing2D.GraphicsPath Shape(string name) => ToPath(Geometry.Parse(Data(name)));
    internal static D.Drawing2D.GraphicsPath ToPath(Geometry geometry)
    {
        var flattened = geometry.GetFlattenedPathGeometry(.15, ToleranceType.Absolute);
        var path = new D.Drawing2D.GraphicsPath(flattened.FillRule == FillRule.Nonzero ? D.Drawing2D.FillMode.Winding : D.Drawing2D.FillMode.Alternate);
        foreach (var figure in flattened.Figures)
        {
            path.StartFigure();
            var pts = new List<D.PointF> { new((float)figure.StartPoint.X, (float)figure.StartPoint.Y) };
            foreach (var segment in figure.Segments)
            {
                if (segment is PolyLineSegment poly) pts.AddRange(poly.Points.Select(p => new D.PointF((float)p.X, (float)p.Y)));
                if (segment is LineSegment line) pts.Add(new D.PointF((float)line.Point.X, (float)line.Point.Y));
            }
            if (pts.Count > 1) path.AddLines(pts.ToArray());
            if (figure.IsClosed) path.CloseFigure();
        }
        return path;
    }
}
