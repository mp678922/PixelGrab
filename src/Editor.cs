using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Bitmap = System.Drawing.Bitmap;
using Point = System.Drawing.Point;
using LabelMark = PixelGrab.EditorDocument.Label;
using Mark = PixelGrab.EditorDocument.Mark;

namespace PixelGrab;

internal sealed partial class Editor : Window
{
    readonly Preferences prefs;
    readonly bool reviewOnly;
    readonly Func<Bitmap, bool>? complete;
    internal void ShowForInput()=>UI.OpenForInput(this,image);
    readonly Image image = new() { Stretch = Stretch.Fill, Cursor = Cursors.Cross, Focusable = true, FocusVisualStyle = null };
    readonly Grid canvas = new();
    readonly Canvas overlay = new() { ClipToBounds = true };
    readonly System.Windows.Shapes.Rectangle outline = new() { Stroke = UI.Brush("#B5001824"), StrokeThickness = 3, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
    readonly System.Windows.Shapes.Rectangle guide = new() { StrokeThickness = 1.5, StrokeDashArray = new DoubleCollection { 4, 3 }, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
    readonly ScrollViewer scroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    readonly TextBlock status = UI.Text("", 13, UI.Muted);
    readonly Slider thickness = new() { Minimum = 1, Maximum = 24, Value = 4, Width = 85, IsSnapToTickEnabled = true, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBox input = new()
    {
        Visibility = Visibility.Collapsed, FontFamily = new FontFamily("Microsoft JhengHei UI"), FontWeight = FontWeights.Bold,
        BorderThickness = new Thickness(1.5), Padding = new Thickness(2, 0, 2, 0),
        AcceptsReturn = true, MinLines = 1, VerticalContentAlignment = VerticalAlignment.Top,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto
    };
    readonly Dictionary<Tool, Button> buttons = [];
    readonly Dictionary<D.Color, Button> swatches = [];
    readonly List<Point> points = [];
    readonly Button undoButton, redoButton;
    readonly TextBlock widthLabel = UI.Text(L.T("粗細"), 13);

    readonly string[] names = [L.T("畫筆"), L.T("螢光筆"), L.T("橡皮擦"), L.T("箭頭"), L.T("直線"), L.T("矩形"), L.T("橢圓"), L.T("文字"), L.T("編號"), L.T("遮蔽"), L.T("馬賽克"), L.T("模糊"), L.T("裁切")];
    readonly EditorDocument doc;
    Tool? tool;
    D.Color color = D.Color.FromArgb(226, 58, 66);
    bool fit = true, moved;
    double scale = 1;
    long lastPaint;
    int selected = -1;
    LabelMark? dragging, editing;
    Point textOrigin;
    bool Typing => input.Visibility == Visibility.Visible;
    Bitmap bitmap => doc.Image;

    public Editor(Bitmap start, Preferences prefs, Func<Bitmap, bool>? complete = null, D.Rectangle? location = null, Storage? store = null,
        bool unretained = false, bool copyFailed = false, IEnumerable<Mark>? marks = null, bool reviewOnly = false)
    {
        this.reviewOnly = reviewOnly;
        this.prefs = prefs; this.complete = complete; this.store = store;
        styles = store?.ReadTools() ?? [];
        defaults = typeStyle = store?.ReadTextStyle() ?? new TextStyle();
        doc = new EditorDocument(start);
        if (marks != null) foreach (var mark in marks) doc.Add(mark);
        protectOriginal = complete != null || unretained;
        retryCopy = copyFailed;
        UI.Surface(this, complete == null ? L.T("PixelGrab    /    編輯圖片") : L.T("PixelGrab    /    直接標註"), 1024, 700);
        MinHeight = 430; MinWidth = 620;
        if (location is D.Rectangle area)
        {
            var work = F.Screen.FromRectangle(area).WorkingArea;
            var source = Application.Current.MainWindow is Window host ? PresentationSource.FromVisual(host) : null;
            var matrix = source?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
            Width = Compat.Clamp(area.Width * matrix.M11 + 44, MinWidth, Math.Max(MinWidth, work.Width * matrix.M11));
            Height = Compat.Clamp(area.Height * matrix.M22 + 248, MinHeight, Math.Max(MinHeight, work.Height * matrix.M22));
            SourceInitialized += (_, _) =>
            {
                var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                Desktop.GetWindowRect(handle, out var r);
                Desktop.SetWindowPos(handle, IntPtr.Zero, Compat.Clamp(area.X - 16, work.Left, Math.Max(work.Left, work.Right - r.Bounds.Width)),
                  Compat.Clamp(area.Y - 162, work.Top, Math.Max(work.Top, work.Bottom - r.Bounds.Height)), 0, 0, 0x5);
            };
        }
        scroll.SetResourceReference(BackgroundProperty, "Workbench");
        input.SetResourceReference(BorderBrushProperty, "Focus");
        guide.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Primary");
        var root = new DockPanel();
        var tools = new UniformGrid { Rows = 1, Columns = 10 }.Space(10, 6, 10, 6);
        pointerButton = EditorIcons.Button(L.T("選取"), () => Select(null), vertical: true);
        tools.Children.Add(pointerButton);
        Toolbar(tools);
        tools.SizeChanged += (_, _) =>
        {
            foreach (var button in buttons.Values)
                ((TextBlock)((StackPanel)button.Content).Children[1]).FontSize = tools.ActualWidth < 660 ? 12 : 13;
        };
        var toolbar = new Border { Child = tools, BorderThickness = new Thickness(0, 0, 0, 2) };
        toolbar.SetResourceReference(Border.BackgroundProperty, "Paper");
        toolbar.SetResourceReference(Border.BorderBrushProperty, "Line");
        UI.Dock(root, toolbar, Dock.Top);
        InitParty(toolbar,tools);
        CreateOptions();
        UI.Dock(root, options, Dock.Top);
        CreateProtection(root);
        var footer = new DockPanel().Space(10, 7, 10, 7);
        Button ActionIcon(string name, Action click, string? tip = null)
        {
            var button = EditorIcons.Compact(name, click, tip);
            button.Padding = new Thickness(7, 6, 7, 6);
            return button;
        }
        undoButton = ActionIcon(L.T("復原"), () => Move(false), L.T("復原  Ctrl + Z"));
        redoButton = ActionIcon(L.T("重做"), () => Move(true), L.T("重做  Ctrl + Y"));
        if (complete != null) UI.Dock(footer, EditorIcons.Button(L.T("完成標註"), Commit, true), Dock.Right);
        if (!reviewOnly) UI.Dock(footer, EditorIcons.Button(L.T("另存"), Save), Dock.Right);
        if (!reviewOnly) UI.Dock(footer, EditorIcons.Button(L.T("複製"), Copy, complete == null), Dock.Right);
        UI.Dock(footer, ActionIcon(L.T("縮小"), () => Zoom(.8)), Dock.Left);
        UI.Dock(footer, ActionIcon(L.T("適合視窗"), () => { fit = true; LayoutImage(); }), Dock.Left);
        UI.Dock(footer, ActionIcon(L.T("放大"), () => Zoom(1.25)), Dock.Left);
        UI.Dock(footer, undoButton.Space(9, 2, 2, 2), Dock.Left);
        UI.Dock(footer, redoButton, Dock.Left);
        UI.Dock(footer, ActionIcon(L.T("順轉 90°"), () => Transform(doc.Rotate)), Dock.Left);
        UI.Dock(footer, ActionIcon(L.T("調整尺寸"), ResizeImage), Dock.Left);
        if (!reviewOnly) UI.Dock(footer, ActionIcon(L.T("辨識文字"), async () => { try { FinishText(); using var copy = (Bitmap)bitmap.Clone(); if(store?.Recognized is { } receive) receive(await Images.ReadText(copy),copy); else await UI.Ocr(copy); } catch (Exception e) { UI.Error(e.Message); } }), Dock.Left);
        status.TextTrimming = TextTrimming.None;
        status.TextWrapping = TextWrapping.Wrap;
        status.SetBinding(ToolTipProperty, new System.Windows.Data.Binding("Text") { Source = status });
        UI.Dock(root, footer, Dock.Bottom);
        status.HorizontalAlignment=HorizontalAlignment.Center;
        UI.Dock(root,status.Space(12,3,12,0),Dock.Bottom);
        canvas.HorizontalAlignment = HorizontalAlignment.Center; canvas.VerticalAlignment = VerticalAlignment.Center;
        canvas.Children.Add(image); canvas.Children.Add(overlay);
        overlay.Children.Add(outline); overlay.Children.Add(guide); overlay.Children.Add(input);
        ObjectOptions();
        scroll.Content = canvas; root.Children.Add(scroll); Content = root;
        input.TextChanged += (_, _) => { if (Typing) PositionInput(); };
        void ViewportChanged(object sender, SizeChangedEventArgs e) => LayoutImage();
        scroll.SizeChanged += ViewportChanged;
        image.MouseLeftButtonDown += (_, e) =>
        {
            image.Focus();
            BeginGesture(Coord(e), e.ClickCount);
            if (points.Count > 0) image.CaptureMouse();
            e.Handled = true;
        };
        image.PreviewMouseWheel+=(_,e)=>{
            if(PartyWheel(e.Delta)){e.Handled=true;return;}
            if(!StepBrush(e.Delta))return;
            BrushPreview(e.GetPosition(image));e.Handled=true;
        };
        image.MouseMove += (_, e) =>
        {
            if(eyeAnchor!=null){LookAt(Coord(e));return;}
            if(aiming){Aim(Coord(e),false);return;}
            if(partyMode && !image.IsMouseCaptured)HoverParty(Coord(e));
            BrushPreview(e.GetPosition(image));
            if (image.IsMouseCaptured) DragGesture(Coord(e));
            else if (pointer) image.Cursor = HandleAt(Coord(e)) >= 0 ? Cursors.Hand :
                doc.Pick(Coord(e)) != null ? Cursors.SizeAll : Cursors.Arrow;
            else if (tool == Tool.Text) image.Cursor = doc.Hit(Coord(e)) != null ? Cursors.SizeAll : Cursors.IBeam;
        };
        image.MouseLeftButtonUp += (_, e) =>
        {
            if (points.Count == 0) return;
            var end = Coord(e);
            try { EndGesture(end); }
            catch (Exception ex) { UI.Error(ex.Message); }
            finally { if (image.IsMouseCaptured) image.ReleaseMouseCapture(); }
        };
        image.LostMouseCapture += (_, _) => CancelGesture();
        PreviewKeyDown += OnEditorKey;
        Closed += (_, _) =>
        {
            scroll.SizeChanged -= ViewportChanged;
            image.Source = null;
            doc.Dispose();
        };
        Select(null); UpdateImage();
    }
    void OnEditorKey(object sender, KeyEventArgs e)
    {
        if(partySign?.IsKeyboardFocusWithin==true)
        {
            if(e.Key is Key.Enter or Key.Escape){
                if(e.Key==Key.Escape && doc.GetObject(editSticker)?.Mark.Art is {} art)partySign.Text=art.Sign;
                image.Focus();if(editSticker>=0)FinishSticker();e.Handled=true;
            }
            return;
        }
        if(aiming && e.Key==Key.Escape){CancelAim();e.Handled=true;return;}
        if(partyMode && !Typing && editSticker<0 && image.IsKeyboardFocused && !e.IsRepeat &&
            e.Key is Key.LeftShift or Key.RightShift && StartAim()){Aim(CursorPoint(),false);return;}
        if (widthInput.IsKeyboardFocusWithin || edgeInput.IsKeyboardFocusWithin) return;
        if (family.IsDropDownOpen || strokeWidth.IsDropDownOpen) return;
        if (number.IsKeyboardFocusWithin)
        {
            if (e.Key == Key.Escape) number.Text = (doc.GetObject(selected)?.Mark.Index ?? doc.NextNumber).ToString();
            else if (e.Key != Key.Enter) return;
            image.Focus(); e.Handled = true; return;
        }
        if (fontSize.IsKeyboardFocusWithin)
        {
            if (e.Key == Key.Escape) fontSize.Text = typeStyle.Size.ToString();
            else if (e.Key == Key.Enter) ApplySize();
            else if (e.Key is Key.Up or Key.Down)
            {
                Restyle(typeStyle with { Size = typeStyle.Size + (e.Key == Key.Up ? 1 : -1) });
                e.Handled = true; return;
            }
            else return;
            if (Typing) input.Focus(); else image.Focus();
            e.Handled = true; return;
        }
        if (e.Key == Key.Escape)
        {
            if (Typing) FinishText(cancel: true);
            else if (points.Count > 0) { CancelGesture(); image.ReleaseMouseCapture(); }
            else if (eyeAnchor!=null) ClearEyes();
            else if (selected >= 0) SelectObject(-1);
            else if (partyMode && pointer) ToggleParty(false);
            else if (tool != null) Select(null);
            else Close();
            e.Handled = true;
            return;
        }
        if (points.Count > 0) return;
        if (Typing)
        {
            if (e.Key == Key.Enter && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
            {
                FinishText(); e.Handled = true; return;
            }
            if (input.IsKeyboardFocusWithin && !(e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)) return;
        }
        if (!Typing && selected >= 0 && image.IsKeyboardFocused && e.Key is Key.Left or Key.Up or Key.Right or Key.Down)
        { Nudge(e.Key); e.Handled = true; return; }
        if (!Typing && selected >= 0 && e.Key is Key.Delete or Key.Back)
        {
            DeleteSelected(); e.Handled = true; return;
        }
        if (Keyboard.Modifiers != ModifierKeys.Control) return;
        if (e.Key == Key.D && !Typing) DuplicateSelected();
        else if (e.Key == Key.Z) Move(false);
        else if (e.Key == Key.Y) Move(true);
        else if (reviewOnly && e.Key is Key.C or Key.S)
        {
            warning.Text = L.T("按「完成標註」才能輸出，請先檢查圖片內容。");
        }
        else if (e.Key == Key.C) Copy();
        else if (e.Key == Key.S) Save();
        else if (e.Key == Key.Enter && complete != null) Commit();
        else return;
        e.Handled = true;
    }
    internal void Select(Tool? t)
    {
        CancelAim();HideGhost();ReleaseCupPreview();editSticker=-1;
        ClearEyes();
        FinishText(); selected = -1;
        pointer = t == null; UI.SetPrimary(pointerButton, pointer);
        tool = t;
        SetButtons(t==Tool.Party?null:t);
        SyncParty();
        image.Cursor = t == null ? Cursors.Arrow : t == Tool.Text ? Cursors.IBeam : Cursors.Cross;
        ShowOptions(); LayoutImage();
    }
    static bool HasArea(Tool? t) => t is Tool.Crop or Tool.Pixelate or Tool.Blur or Tool.Mask or Tool.Box or Tool.Ellipse;
    Mark Stroke() => new(tool!.Value, tool == Tool.Number ? [points[0]] : tool is Tool.Pen or Tool.Highlight or Tool.Eraser ? [.. points] : [points[0], points[points.Count - 1]],
        color, (int)thickness.Value, Index: tool == Tool.Number && int.TryParse(number.Text, out int n) ? n : doc.NextNumber,
        Feather: tool == Tool.Blur ? (int)feather.Value : 0, Filled: tool is Tool.Box or Tool.Ellipse && filled.IsChecked == true);
    Point Coord(MouseEventArgs e)
    {
        var p = e.GetPosition(image);
        return new Point(Compat.Clamp((int)(p.X / scale), 0, bitmap.Width), Compat.Clamp((int)(p.Y / scale), 0, bitmap.Height));
    }
    internal void BeginGesture(Point start, int clicks = 1)
    {
        FinishText();
        handle = -1; moved = false; lastPaint = 0; points.Clear();
        if(HandlePartyPress(start,clicks))return;
        if(!pointer && tool==Tool.Party){
            BeginParty(start);
            return;
        }
        if (pointer) { StartPicking(start, clicks); return; }
        dragging = tool == Tool.Text ? doc.Hit(start) : null;
        selected = dragging?.Id ?? -1;
        if (tool == Tool.Text) LoadStyle(dragging?.Mark.Lettering ?? defaults);

        LayoutImage();
        if (clicks >= 2 && dragging != null)
        {
            BeginText(start, dragging);
            dragging = null;
            return;
        }
        points.Add(start);
    }
    Mark Shifted(Point pt) => dragging!.Drag(handle, points[0], pt, bitmap.Size);
    bool PassedThreshold(Point pt) => Math.Max(Math.Abs(pt.X - points[0].X), Math.Abs(pt.Y - points[0].Y)) * scale >= 3;
    internal void DragGesture(Point pt)
    {
        if (points.Count == 0 || points[points.Count - 1] == pt) return;
        if(!pointer && tool==Tool.Party){DragParty(pt);return;}
        if (points.Count > 1 && tool is not (Tool.Pen or Tool.Highlight or Tool.Eraser)) points[points.Count - 1] = pt;
        else points.Add(pt);
        if (pointer || tool == Tool.Text)
        {
            if (dragging == null || (!moved && !PassedThreshold(pt))) return;
            moved = true;
            ShowSelection(doc.GetObject(selected, Shifted(pt)));
        }
        if (!pointer && HasArea(tool))
        {
            var r = Selection.Between(points[0], pt);
            ShowGuide(r); status.Text = L.F("{0}   ·   {1} × {2} px   ·   Esc 取消", names[(int)tool!.Value], r.Width, r.Height);
            if (tool is Tool.Crop or Tool.Blur or Tool.Pixelate or Tool.Mask) return;
            if (r.Width == 0 || r.Height == 0) { image.Source = Images.Source(bitmap); return; }
        }
        long now = Compat.Milliseconds;
        if (now - lastPaint < 24) return;
        lastPaint = now;
        using var preview = dragging != null ? doc.PreviewLabel(selected, Shifted(pt)) : doc.Preview(Stroke());
        image.Source = Images.Source(preview);
    }
    internal void EndGesture(Point end)
    {
        if (points.Count == 0) return;
        try
        {
            if (points[points.Count - 1] != end) points.Add(end);
            if (pointer) { EndPicking(end); return; }
            if (tool==Tool.Party){EndParty(end);return;}
            if (tool == Tool.Text)
            {
                if (dragging == null) BeginText(points[0], null);
                else if (moved || PassedThreshold(end))
                {
                    var next = Shifted(end);
                    if (next.Origin != dragging.Mark.Origin) doc.ChangeLabel(selected, next);
                }
                return;
            }
            if (HasArea(tool))
            {
                var r = Selection.Between(points[0], end);
                if (r.Width < 1 || r.Height < 1) return;
                if (tool == Tool.Crop) { fit = true; doc.Crop(r); return; }
            }
            if (tool is Tool.Line or Tool.Arrow && points[0] == end) return;
            var stroke=Stroke();
            doc.Add(stroke);
            if (tool == Tool.Number) number.Text = (stroke.Index+1).ToString();
        }
        finally
        {
            points.Clear(); dragging = null;
            if (!Typing) UpdateImage();
        }
    }
    internal void CancelGesture()
    {
        if (points.Count == 0) return;
        points.Clear(); dragging = null;
        if (pointer) SelectObject(selected);
        StopWarp();
        UpdateImage();
    }
    void ShowGuide(D.Rectangle? box)
    {
        foreach (var shape in new[] { outline, guide })
        {
            shape.Visibility = box.HasValue ? Visibility.Visible : Visibility.Collapsed;
            if (box is not D.Rectangle r) continue;
            Canvas.SetLeft(shape, r.Left * scale);
            Canvas.SetTop(shape, r.Top * scale);
            shape.Width = r.Width * scale;
            shape.Height = r.Height * scale;
        }
        if (tool is Tool.Blur or Tool.Pixelate or Tool.Crop or Tool.Mask)
            guide.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "GuideTint");
        else guide.Fill = null;
    }
    void BeginText(Point point, LabelMark? existing)
    {
        editing = existing;
        selected = existing?.Id ?? -1;
        textOrigin = existing?.Mark.Origin ?? point;
        if (existing != null)
        {
            using var without = doc.PreviewLabel(existing.Id, null);
            image.Source = Images.Source(without);
            LoadStyle(existing.Mark.Lettering);
        }
        input.Text = existing?.Mark.Text ?? "";
        input.Visibility = Visibility.Visible;
        input.IsUndoEnabled = false; input.IsUndoEnabled = true;
        UpdateStyle(); LayoutImage();
        input.Focus(); input.SelectAll();
    }
    void PositionInput()
    {
        var p = editing?.Map(textOrigin) ?? textOrigin;
        double angle = editing == null ? 0 : Math.Atan2(editing.ToCanvas.M12, editing.ToCanvas.M11);
        double ratio = editing == null ? 1 : Math.Sqrt(Math.Pow(editing.ToCanvas.M11, 2) + Math.Pow(editing.ToCanvas.M12, 2));
        input.FontFamily = typeStyle.Face.Font;
        input.FontSize = Compat.Clamp(typeStyle.Size * scale * ratio, 12, 512);
        input.Foreground = new SolidColorBrush(Color.FromArgb(255, color.R, color.G, color.B));
        input.Background = color.GetBrightness() > .65 ? UI.Brush("#ED14212A") : UI.Brush("#F5FFFFFF");
        input.LayoutTransform = new RotateTransform(angle * 180 / Math.PI);
        double width = canvas.Width, height = canvas.Height;
        bool vertical = Math.Abs(Math.Sin(angle)) > .5;
        input.MaxWidth = Math.Max(1, vertical ? height : width);
        input.MaxHeight = Math.Max(1, vertical ? width : height);
        input.MinWidth = Math.Min(input.MaxWidth, 112);
        input.Measure(new Size(width, height));
        double w = input.DesiredSize.Width, h = input.DesiredSize.Height;
        double x = p.X * scale - (Math.Cos(angle) < -.5 || Math.Sin(angle) > .5 ? w : 0);
        double y = p.Y * scale - (Math.Cos(angle) < -.5 || Math.Sin(angle) < -.5 ? h : 0);
        Canvas.SetLeft(input, Compat.Clamp(x, 0, Math.Max(0, width - w)));
        Canvas.SetTop(input, Compat.Clamp(y, 0, Math.Max(0, height - h)));
    }
    internal void FinishText(bool cancel = false)
    {
        if (!Typing) return;
        var value = input.Text;
        if (!cancel)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                if (editing != null) doc.ChangeLabel(editing.Id, null);
                selected = -1;
            }
            else
            {
                var mark = new Mark(Tool.Text, [textOrigin], color, 0, value, Style: typeStyle);
                if (editing == null)
                {
                    var size = typeStyle.Measure(value);
                    var anchor = new Point(Compat.Clamp(textOrigin.X, 0, Math.Max(0, bitmap.Width - size.Width)),
                        Compat.Clamp(textOrigin.Y, 0, Math.Max(0, bitmap.Height - size.Height)));
                    selected = doc.Add(mark with { Path = [anchor] });
                }
                else if (editing.Mark.Text != value || editing.Mark.Lettering != typeStyle)
                    ReplaceLabel(editing, mark);
                if (editing == null || editing.Mark.Lettering != typeStyle) RememberStyle();
            }
        }
        if (input.IsKeyboardFocusWithin) image.Focus();
        input.Visibility = Visibility.Collapsed;
        editing = null;
        if (cancel || selected < 0) LoadStyle(doc.GetLabel(selected)?.Mark.Lettering ?? defaults);
        UpdateImage();
    }
    void LayoutImage()
    {
        if (fit) scale = Math.Min(1, Math.Min(Math.Max(scroll.ActualWidth - 10, 1) / bitmap.Width, Math.Max(scroll.ActualHeight - 10, 1) / bitmap.Height));
        canvas.Width = bitmap.Width * scale; canvas.Height = bitmap.Height * scale;
        ShowSelection(Typing ? null : doc.GetObject(selected));
        objectActions.Visibility = When(selected >= 0 && !Typing);
        if (Typing) PositionInput();
        status.Text = partyMode && editSticker>=0 ? L.T("選造型或改字，按勾號完成") :
            partyMode && !pointer ? PartyHint() :
            partyMode && pointer && doc.GetObject(selected)?.Mark.Art?.Sticker==true ? L.T("滾輪縮放 · 拖曳旋轉點 · Ctrl 拖曳複製") :
            partyMode && pointer && selected<0 && !Typing ? L.T("選工具開始玩 · 按住 Shift 讓眼睛一起看") :
            pointer && selected >= 0 && !Typing ? L.T("拖曳移動　方向鍵微調　Delete 刪除")
            : tool == null ? L.F("{0} × {1}   ·   {2:P0}   ·   選擇工具開始編輯", bitmap.Width, bitmap.Height, scale)
            : Typing ? L.T("Enter 完成　Shift + Enter 換行　Esc 取消")
            : tool == Tool.Number ? L.F("下一個編號 {0}　·　連續點擊自動遞增", number.Text)
            : tool is Tool.Pen or Tool.Highlight or Tool.Eraser ? L.T("滾輪調整筆刷大小　·　拖曳繪製")
            : tool == Tool.Text ? L.T("點一下新增　拖曳移動　雙擊改字　Delete 刪除")
            : tool is Tool.Pixelate or Tool.Blur ? L.T("拖曳選取範圍，機密資訊請用實色遮蔽")
            : $"{bitmap.Width} × {bitmap.Height}   ·   {scale:P0}";
    }
    internal bool StepBrush(int delta)
    {
        if(pointer || points.Count>0 || Keyboard.Modifiers!=ModifierKeys.None || tool is not (Tool.Pen or Tool.Highlight or Tool.Eraser))return false;
        thickness.Value=Compat.Clamp(thickness.Value+Math.Sign(delta),thickness.Minimum,thickness.Maximum);
        return true;
    }
    void Zoom(double factor) { fit = false; scale = Compat.Clamp(scale * factor, .015, 8); LayoutImage(); }
    void UpdateImage() { HideGhost(); image.Source = Images.Source(bitmap); LayoutImage(); UpdateChoices(); undoButton.IsEnabled = doc.CanUndo; redoButton.IsEnabled = doc.CanRedo; UpdateProtection(); }
    void Transform(Action transform)
    {
        CancelAim();if(editSticker>=0)Select(null);
        ClearEyes();
        FinishText(); transform(); fit = true; selected = -1;
        SelectObject(-1);
        UpdateImage();
    }
    internal void Move(bool forward)
    {
        CancelAim();if(editSticker>=0)Select(null);
        ClearEyes();
        FinishText(); doc.MoveHistory(forward);
        SelectObject(selected);
        UpdateImage();
    }
    void ResizeImage()
    {
        FinishText();
        var dialog = new Window { Owner = this, ResizeMode = ResizeMode.NoResize };
        UI.Surface(dialog, L.T("等比例縮放"), 322, 206);
        var row = new StackPanel { Margin = new Thickness(18) };
        row.Children.Add(UI.Text(L.T("輸入新的寬度（像素）")).Space(0, 0, 0, 7));
        var field = new TextBox { Text = bitmap.Width.ToString() }; row.Children.Add(field);
        row.Children.Add(UI.Btn(L.T("套用"), () =>
        {
            if (!int.TryParse(field.Text, out int width) || width is < 1 or > 32767) throw new ArgumentException(L.T("請輸入 1 至 32767"));
            int height = Math.Max(1, (int)Math.Round(bitmap.Height * (double)width / bitmap.Width));
            Transform(() => doc.Resize(new D.Size(width, height))); dialog.Close();
        }, true).Space(0, 12, 0, 0));
        dialog.Content = row; dialog.ShowDialog();
    }
}
