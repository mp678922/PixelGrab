using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using PixelGrab;
using ImageView = System.Windows.Controls.Image;
using W = System.Windows;
using Key = System.Windows.Input.Key;
using Keyboard = System.Windows.Input.Keyboard;
using Mark = PixelGrab.EditorDocument.Mark;

internal static partial class Checks
{
    static void CheckEditorRendering()
    {
        CheckSoftEdges();
        using var source = new Bitmap(122, 89, PixelFormat.Format32bppArgb);
        for (int y = 0; y < source.Height; y++)
        for (int x = 0; x < source.Width; x++)
            source.SetPixel(x, y, Color.FromArgb((x * 3 + y * 17) & 255, y * 2, x, 183));
        bool EqualPixels(Bitmap a, Bitmap b) =>
            a.Size == b.Size && Enumerable.Range(0, a.Width * a.Height).All(i =>
                a.GetPixel(i % a.Width, i / a.Width).ToArgb() == b.GetPixel(i % a.Width, i / a.Width).ToArgb());
        Point[] curve = [new(0, 0), new(110, 43), new(25, 71), new(122, 89)];
        using var test = (Bitmap)source.Clone();
        Images.Draw(test, source, Tool.Eraser, curve, Color.White, 5, "", 0);
        Images.Draw(test, source, Tool.Eraser, [new(34, 36)], Color.Red, 7, "", 0);
        Check(EqualPixels(test, source), "eraser leaves every clean BGRA pixel unchanged including transparent stroke edges");
        using (var g = Graphics.FromImage(test)) g.Clear(Color.Magenta);
        Images.Draw(test, source, Tool.Eraser, curve, Color.White, 5, "", 0);
        Check(Enumerable.Range(0, test.Width * test.Height).All(i =>
        {
            int x = i % test.Width, y = i / test.Width, value = test.GetPixel(x, y).ToArgb();
            return value == Color.Magenta.ToArgb() || value == source.GetPixel(x, y).ToArgb();
        }) && test.GetPixel(110, 43) == source.GetPixel(110, 43) && test.GetPixel(3, 84).ToArgb() == Color.Magenta.ToArgb(),
            "diagonal eraser only restores original pixels or preserves untouched pixels");
        Images.Draw(test, source, Tool.Eraser, [new(7, 81)], Color.White, 4, "", 0);
        Check(test.GetPixel(7, 81) == source.GetPixel(7, 81), "single-click eraser restores alpha");
        using var doc = new EditorDocument(new Bitmap(320, 180));
        doc.Add(new Mark(Tool.Box, [new(10, 10), new(295, 150)], Color.Green, 3));
        using var under = (Bitmap)doc.Image.Clone();
        int id = doc.Add(new Mark(Tool.Text, [new(12, 18)], Color.Red, 4, "原文 123"));
        using var labeled = (Bitmap)doc.Image.Clone();
        var label = doc.Hit(new(20, 23))!;
        Check(label.Id == id && !EqualPixels(under, labeled), "text hit test and draw");
        using (var preview = doc.PreviewLabel(id, null))
            Check(EqualPixels(preview, under) && EqualPixels(doc.Image, labeled), "editing hides just the selected label, leaving original intact");
        doc.ChangeLabel(id, label.Moved(new(80, 45), doc.Image.Size));
        Check(doc.Hit(new(20, 23)) == null && doc.Hit(new(100, 78))?.Id == id, "label is draggable and old position cleared");
        doc.MoveHistory(false);
        Check(EqualPixels(doc.Image, labeled), "undo move restores original text pixels");
        doc.MoveHistory(true);
        var moved = doc.GetLabel(id)!;
        doc.Add(new Mark(Tool.Mask, [new(90, 60), new(150, 100)], Color.Black, 4));
        doc.ChangeLabel(id, moved.Mark with { Text = "重新編輯" });
        Check(doc.GetLabel(id)?.Mark.Text == "重新編輯" && Enumerable.Range(0, 60 * 40).All(i =>
            doc.Image.GetPixel(90 + i % 60, 60 + i / 60).ToArgb() == Color.Black.ToArgb()),
            "editing text preserves later opaque redaction");
        doc.Crop(new Rectangle(50, 25, 225, 140));
        doc.Rotate();
        doc.Resize(new Size(280, 450));
        var transformed = doc.GetLabel(id)!;
        var bounds = transformed.Bounds;
        Check(doc.Hit(new(bounds.Left + 4, bounds.Top + 4))?.Id == id && bounds.Bottom > bounds.Top,
            "text stays selectable after crop, rotate and resize");
        doc.ChangeLabel(id, transformed.Moved(new(-10, 14), doc.Image.Size));
        var movedBounds = doc.GetLabel(id)!.Bounds;
        Check(movedBounds.Location == new Point(bounds.X - 10, bounds.Y + 14), "screen movement maps back through transforms");
        doc.ChangeLabel(id, null);
        Check(doc.GetLabel(id) == null, "delete text");
        doc.MoveHistory(false);
        Check(doc.GetLabel(id)?.Mark.Text == "重新編輯", "restore deleted text");
        using var art = new Bitmap(560, 310);
        using (var g = Graphics.FromImage(art)) g.Clear(Color.White);
        using var ink = new InkLayer(art, new Rectangle(10, 10, 470, 180), new Rectangle(0, 0, 560, 310));
        ink.Down(new Point(ink.Toolbar.Left + ink.Toolbar.Width / 2, 210));
        ink.Down(new Point(20, 25)); ink.Move(new Point(220, 130), false);
        using var previewInk = ink.Extract();
        Check(previewInk.GetPixel(60, 60).ToArgb() == Color.White.ToArgb(), "in-place selection guide is never exported");
        using var graphics = Graphics.FromImage(art);
        using var font = new Font("Microsoft JhengHei UI", 11, FontStyle.Bold);
        ink.Paint(graphics, font);
        ink.Move(new Point(220, 130), true);
        using var applied = ink.Extract();
        Check(applied.GetPixel(60, 60).ToArgb() == Color.Black.ToArgb(), "in-place mask applied on release");
    }

    static void CheckSoftEdges()
    {
        using var original = new Bitmap(100, 80);
        for (int y = 0; y < 80; y++)
        for (int x = 0; x < 100; x++)
            original.SetPixel(x, y, Color.FromArgb(110 + y, x % 2 == 0 ? Color.Black : Color.White));
        using var hard = (Bitmap)original.Clone();
        using var soft = (Bitmap)original.Clone();
        var area = new Point[] { new(8, 8), new(92, 72) };
        Images.Draw(hard, original, Tool.Blur, area, Color.Black, 5, "", 0);
        Images.Draw(soft, original, Tool.Blur, area, Color.Black, 5, "", 0, feather: 12);
        Check(soft.GetPixel(8, 25) == original.GetPixel(8, 25) && hard.GetPixel(8, 25) != original.GetPixel(8, 25)
            && soft.GetPixel(23, 7) == original.GetPixel(23, 7) && soft.GetPixel(91, 25) == original.GetPixel(91, 25),
            "feather restores outer border and does not extend outside the selection");
        Check(soft.GetPixel(40, 10).R > 0 && soft.GetPixel(40, 10).R < soft.GetPixel(40, 14).R
            && soft.GetPixel(40, 14).R < hard.GetPixel(40, 14).R
            && soft.GetPixel(40, 38) == hard.GetPixel(40, 38) && hard.GetPixel(40, 38) != original.GetPixel(40, 38),
            "feather gradually blends into full blur");
        Check(soft.GetPixel(40, 17).A == original.GetPixel(40, 17).A, "feather preserves alpha");
        using var scene = new EditorDocument((Bitmap)original.Clone());
        scene.Add(new Mark(Tool.Blur, area, Color.Black, 5, Feather: 12));
        scene.MoveHistory(false); scene.MoveHistory(true);
        Check(scene.Image.GetPixel(40, 14) == soft.GetPixel(40, 14), "redo keeps chosen feather width");
        Images.Draw(soft, original, Tool.Blur, [new(0, 0), new(3, 3)], Color.Black, 5, "", 0, feather: 64);
        Check(soft.GetPixel(1, 1) != original.GetPixel(1, 1), "small selection keeps full centre blur");
    }

    static void CheckEditorGestures(string root)
    {
        var art = new Bitmap(744, 342);
        using (var g = Graphics.FromImage(art))
        using (var title = new Font("Segoe UI", 29, FontStyle.Bold))
        using (var normal = new Font("Microsoft JhengHei UI", 16))
        {
            g.Clear(Color.White);
            g.FillRectangle(Brushes.AliceBlue, 0, 0, 744, 72);
            g.DrawString("PixelGrab", title, Brushes.DarkSlateGray, 22, 10);
            g.DrawString("操作說明", normal, Brushes.DarkSlateGray, 26, 105);
            g.DrawString("01     選取區域", normal, Brushes.SlateGray, 26, 157);
            g.DrawString("02     加入標註", normal, Brushes.SlateGray, 26, 205);
            g.DrawString("03     複製圖片", normal, Brushes.SlateGray, 26, 253);
        }
        var styleStore = new Storage(Path.Combine(root, "editor-test"));
        var editor = new Editor(art, new Preferences(), store: styleStore);
        CheckBlurExample(root);
        Capture(editor, root, "editor-tools");
        var main = (DockPanel)editor.Content;
        var options = main.Children.OfType<WrapPanel>().Single();
        string VisibleTools() => string.Join(",", options.Children.OfType<StackPanel>()
            .Where(p => p.Visibility == W.Visibility.Visible).Select(p => p.Name));
        Check(options.Visibility == W.Visibility.Collapsed, "no tool options on open");
        foreach (var t in Compat.Values<Tool>().Where(t=>t!=Tool.Party))
        {
            editor.Select(t);
            string expected = t switch
            {
                Tool.Text => "Colors,Lettering,Stroke", Tool.Blur => "Width,BlurEdge",
                Tool.Eraser or Tool.Pixelate => "Width", Tool.Mask => "Colors", Tool.Crop => "", Tool.Number => "Colors,Width,Number",
                _ => "Colors,Width"
            };
            Check(VisibleTools() == expected && (options.Visibility == W.Visibility.Visible) == (expected != ""),
                "contextual options " + t);
        }
        var ribbon = (System.Windows.Controls.Primitives.UniformGrid)main.Children.OfType<Border>().Single().Child;
        Check(ribbon.Children.OfType<Button>().Count(b => b.Content is StackPanel p &&
            p.Children[0] is Viewbox && p.Children[1] is TextBlock text && text.Text != "") == 10, "ten editor buttons have icons and names");
        Check(ribbon.Children.OfType<Button>().Count(b => b.ContextMenu?.Items.Count == 3) == 2, "shape and privacy menus");
        var width = options.Children.OfType<StackPanel>().Single(c => c.Name == "Width").Children.OfType<Slider>().Single();
        editor.Select(Tool.Pen); width.Value = 8; editor.Select(Tool.Arrow);
        Check(width.Value == 4, "pen width does not change arrows");
        width.Value = 6; editor.Select(Tool.Pen); Check(width.Value == 8, "pen width restored");
        var surface = (Grid)main.Children.OfType<ScrollViewer>().Single().Content;
        var image = surface.Children.OfType<ImageView>().Single();
        var overlay = surface.Children.OfType<Canvas>().Single();
        var field = overlay.Children.OfType<TextBox>().Single();
        bool Guide() => overlay.Children.OfType<W.Shapes.Rectangle>().All(b => b.Visibility == W.Visibility.Visible && b.Width > 0 && b.Height > 0);
        byte[] Pixels()
        {
            var source = (BitmapSource)image.Source;
            var buffer = new byte[source.PixelWidth * source.PixelHeight * 4];
            source.CopyPixels(buffer, source.PixelWidth * 4, 0);
            return buffer;
        }
        var clean = Pixels();
        foreach (var tool in new[] { Tool.Crop, Tool.Box, Tool.Ellipse, Tool.Pixelate, Tool.Blur, Tool.Mask })
        {
            editor.Select(tool);
            editor.BeginGesture(new(222, 247)); editor.DragGesture(new(18, 145));
            Check(Guide(), "reverse drag shows temporary bounds " + tool);
            if (tool == Tool.Pixelate) Capture(editor, root, "editor-guide");
            if (tool == Tool.Blur) Capture(editor, root, "editor-blur");
            editor.CancelGesture();
            Check(!Guide() && Pixels().SequenceEqual(clean), "cancel clears bounds without changing pixels " + tool);
        }
        editor.Select(Tool.Arrow);
        editor.BeginGesture(new(350, 130)); editor.EndGesture(new(198, 209));
        editor.Select(Tool.Text);
        editor.BeginGesture(new(354, 109)); editor.EndGesture(new(354, 109));
        field.Text = "請在這裡加上說明";
        Check(field.Visibility == W.Visibility.Visible, "click opens on-canvas text editor");
        Capture(editor, root, "editor-type");
        editor.FinishText();
        var first = Pixels();
        editor.BeginGesture(new(360, 120)); editor.DragGesture(new(390, 180)); editor.EndGesture(new(390, 180));
        Check(Guide() && !first.SequenceEqual(Pixels()), "dragging moves selected text");
        editor.BeginGesture(new(390, 180), 2);
        Check(field.Text == "請在這裡加上說明" && field.Visibility == W.Visibility.Visible, "double click reopens existing label");
        field.Text = "已修改"; editor.FinishText(cancel: true);
        editor.BeginGesture(new(390, 180), 2);
        Check(field.Text == "請在這裡加上說明", "escape restores the original label");
        field.Text = "雙擊文字即可修改"; editor.FinishText();
        var edited = Pixels();
        editor.Move(false); editor.Move(true);
        Check(edited.SequenceEqual(Pixels()), "redo restores edited text");
        editor.BeginGesture(new(390, 180)); editor.EndGesture(new(390, 180));
        Capture(editor, root, "editor-label");
        var sections = options.Children.OfType<StackPanel>().ToDictionary(p => p.Name);
        var type = sections["Lettering"];
        var family = type.Children.OfType<ComboBox>().Single();
        var oldFamily = family.SelectedValue;
        family.SelectedValue = TextStyle.Families.First(f => f.Id != (string)oldFamily && f.Id is "Microsoft JhengHei" or "Segoe UI" or "Arial").Id;
        var widths = sections["Stroke"].Children.OfType<ComboBox>().Single();
        var toggle = sections["Stroke"].Children.OfType<CheckBox>().Single();
        toggle.IsChecked = true;
        toggle.RaiseEvent(new W.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        widths.SelectedItem = 3;
        sections["Colors"].Children.OfType<Button>().ElementAt(1).RaiseEvent(new W.RoutedEventArgs(Button.ClickEvent));
        var selectedStyle = styleStore.ReadTextStyle();
        Check(selectedStyle.Family == (string)family.SelectedValue && selectedStyle.Outline && selectedStyle.StrokeWidth == 3
            && selectedStyle.Fill.ToArgb() == Color.FromArgb(252,204,56).ToArgb(), "font, swatch, outline and width controls persist");
        var custom = selectedStyle with { Size = 36, StrokeArgb = Color.FromArgb(20, 36, 65).ToArgb() };
        editor.Restyle(custom);
        var styled = Pixels();
        bool Contains(Color color) => Enumerable.Range(0, styled.Length / 4).Any(i => BitConverter.ToInt32(styled, 4*i) == color.ToArgb());
        Check(!styled.SequenceEqual(edited) && Contains(custom.Fill) && Contains(custom.Stroke), "selected text changes immediately with actual glyph outline");
        Capture(editor, root, "editor-styled");
        editor.Move(false);
        Check(!styled.SequenceEqual(Pixels()), "undo font size and outline colour");
        editor.Move(true);
        Check(styled.SequenceEqual(Pixels()), "redo font size and outline colour");
        editor.Select(Tool.Pen); editor.Select(Tool.Text);
        editor.BeginGesture(new(390, 180), 2);
        Check(field.Text == "雙擊文字即可修改" && field.FontSize == custom.Size && field.FontFamily.Source == custom.Family,
            "double-click keeps styled label editable");
        editor.Restyle(custom with { Size = 55 });
        editor.FinishText(cancel: true);
        Check(styled.SequenceEqual(Pixels()) && styleStore.ReadTextStyle() == custom, "cancelled edits do not overwrite defaults");
        editor.Width = 620; editor.Height = 440;
        Capture(editor, root, "editor-small");
        editor.Discard();
        var reopened = new Editor(new Bitmap(350, 120), new Preferences(), store: new Storage(styleStore.Root));
        Capture(reopened, root, "editor-restart");
        reopened.Select(Tool.Text);
        var bar = ((DockPanel)reopened.Content).Children.OfType<WrapPanel>().Single().Children.OfType<StackPanel>().ToDictionary(p => p.Name);
        Check((string)bar["Lettering"].Children.OfType<ComboBox>().Single().SelectedValue == custom.Family &&
            bar["Lettering"].Children.OfType<TextBox>().Single().Text == "36" &&
            bar["Stroke"].Children.OfType<CheckBox>().Single().IsChecked == true &&
            (int)bar["Stroke"].Children.OfType<ComboBox>().Single().SelectedItem == 3, "reopened editor restores full local style");
        reopened.Close();
        var tools = styleStore.ReadTools();
        Check(tools[Tool.Arrow].Width == 6 && tools[Tool.Pen].Width == 8, "individual tool defaults persisted");
        styleStore.WriteTextStyle(custom with { Family = "MissingTypeface001", Size = -1, StrokeWidth = 88 });
        var normalized = styleStore.ReadTextStyle();
        Check(normalized.Family != "MissingTypeface001" && normalized.Size == 8 && normalized.StrokeWidth == 12,
            "invalid saved font and size get usable fallback");
    }

    static void CheckBlurExample(string root)
    {
        using var art = new Bitmap(740, 230);
        using (var g = Graphics.FromImage(art))
        using (var font = new Font("Microsoft JhengHei UI", 17, FontStyle.Bold, GraphicsUnit.Pixel))
        {
            g.Clear(Color.White);
            for (int i = 0; i < 2; i++)
            {
                int x = 10 + i * 370;
                g.DrawString(i == 0 ? "邊緣柔化  0 px" : "邊緣柔化  24 px", font, Brushes.DarkSlateGray, x + 2, 9);
                for (int row = 0; row < 12; row++)
                for (int col = 0; col < 25; col++)
                    g.FillRectangle((row + col) % 2 == 0 ? Brushes.Teal : Brushes.LightCyan,
                        x + col * 14, 44 + row * 14, 14, 14);
            }
        }
        Images.Draw(art, art, Tool.Blur, [new(65, 70), new(305, 186)], Color.Black, 4, "", 0);
        Images.Draw(art, art, Tool.Blur, [new(435, 70), new(675, 186)], Color.Black, 4, "", 0, feather: 24);
        art.Save(Path.Combine(root, "editor-feather.png"), ImageFormat.Png);
        Check(art.GetPixel(185, 130) == art.GetPixel(555, 130) && art.GetPixel(65, 131) != art.GetPixel(435, 131),
            "equal centre strength and different feather transition on identical content");
    }

    static void CheckEditorFocus()
    {
        var editor = new Editor(new Bitmap(510, 245), new Preferences()) { Width = 760, Height = 535 };
        try
        {
            editor.Show(); editor.Activate();
            editor.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            var root = (DockPanel)editor.Content;
            var grid = (Grid)root.Children.OfType<ScrollViewer>().Single().Content;
            var overlay = grid.Children.OfType<Canvas>().Single();
            var field = overlay.Children.OfType<TextBox>().Single();
            var area = grid.Children.OfType<ImageView>().Single();
            void Press(Key key)
            {
                var target = (W.UIElement)Keyboard.FocusedElement;
                var e = new System.Windows.Input.KeyEventArgs(Keyboard.PrimaryDevice, W.PresentationSource.FromVisual(target),
                    Environment.TickCount, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
                target.RaiseEvent(e);
            }
            editor.Select(Tool.Text);
            editor.BeginGesture(new(466, 180)); editor.EndGesture(new(466, 180));
            Check(field.IsKeyboardFocused && field.IsVisible, "on-canvas input receives keyboard focus");
            field.Text = "標註"; Press(Key.Enter);
            Check(!field.IsVisible && area.IsKeyboardFocused, "Enter commits and returns focus to canvas");
            editor.BeginGesture(new(480, 185), 2);
            Check(field.Text == "標註" && field.IsKeyboardFocused && field.SelectedText == "標註", "double click selects label for replacement");
            field.Text = "修改這段文字\r\n多行測試"; Press(Key.Enter);
            var bounds = overlay.Children.OfType<W.Shapes.Rectangle>().First();
            Check(Canvas.GetLeft(bounds) + bounds.Width <= grid.Width + 1 && Canvas.GetTop(bounds) + bounds.Height <= grid.Height + 1,
                "longer replacement label stays inside the image");
            Press(Key.Delete);
            Check(!bounds.IsVisible, "Delete removes selected text");
            editor.Move(false);
            editor.BeginGesture(new(400, 185), 2);
            Check(field.Text.Contains("多行測試") && field.IsKeyboardFocused, "undo restores multiline label and hit target");
            Press(Key.Escape);
            Check(editor.IsVisible && !field.IsVisible, "Escape leaves text editor without closing window");
            editor.Select(Tool.Blur);
            editor.BeginGesture(new(10, 20)); editor.DragGesture(new(170, 103));
            Press(Key.Escape);
            Check(editor.IsVisible && !bounds.IsVisible, "Escape dismisses filter bounds without closing window");
            editor.Select(Tool.Text);
            editor.BeginGesture(new(400, 185)); editor.EndGesture(new(400, 185));
            var fields = root.Children.OfType<WrapPanel>().Single().Children.OfType<StackPanel>();
            var px = fields.Single(group => group.Name == "Lettering").Children.OfType<TextBox>().Single();
            px.Focus(); px.Text = "42"; Press(Key.Enter);
            Check(px.Text == "42" && area.IsKeyboardFocused && bounds.IsVisible, "typing a font size updates selected text and returns canvas focus");
            px.Focus(); px.Text = "5"; Press(Key.Escape);
            Check(px.Text == "42" && editor.IsVisible, "escape restores font size field without deleting text");
            editor.Select(Tool.Text);
            editor.Select(null);
            var before = area.Source;
            editor.BeginGesture(new(10, 50)); editor.EndGesture(new(60, 72));
            Check(ReferenceEquals(before, area.Source), "no accidental drawing with the toolbar collapsed");
            var cat=(ContentControl)editor.Template.FindName("CaptionCat",editor);
            void TapCat()=>cat.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(
                System.Windows.Input.Mouse.PrimaryDevice,Environment.TickCount,System.Windows.Input.MouseButton.Left)
                {RoutedEvent=W.UIElement.PreviewMouseLeftButtonDownEvent});
            TapCat();
            Check(editor.PartyMode && W.Shell.WindowChrome.GetIsHitTestVisibleInChrome(cat) &&
                ((W.FrameworkElement)cat.Template.FindName("Shades",cat)).IsVisible,"cat in caption opens party");
            var prior=editor.Document.Recipe.Length;
            for(int i=0;i<5;i++)TapCat();
            Check(editor.PartyMode && editor.Document.Recipe.Length==prior+8,"five taps launch cat rush");
            editor.Move(false);
            editor.ChooseParty(PartyKind.Eyes);
            editor.BeginGesture(new(120,100));Press(Key.Escape);
            Check(editor.Document.Recipe.Length==prior && editor.IsVisible,"cancel eye placement");
            editor.ToggleParty(false);
        }
        finally { editor.Discard(); }
    }
}
