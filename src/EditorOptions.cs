using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Mark = PixelGrab.EditorDocument.Mark;
using LabelMark = PixelGrab.EditorDocument.Label;

namespace PixelGrab;

internal sealed partial class Editor
{
    readonly Storage? store;
    readonly WrapPanel options = new() { Name = "ToolOptions", Margin = new Thickness(12, 4, 12, 4) };
    readonly StackPanel palette = Group("Colors"), penSize = Group("Width"), lettering = Group("Lettering"),
        stroke = Group("Stroke"), blurEdge = Group("BlurEdge");
    readonly ComboBox family = new() { Name = "FontFamilyPicker", Width = 176, DisplayMemberPath = "Name", SelectedValuePath = "Id",
        IsTextSearchEnabled = true, MaxDropDownHeight = 320, ToolTip = L.T("選擇已安裝的字型") };
    readonly TextBox fontSize = new() { Name = "FontPixels", Width = 45, MaxLength = 3, TextAlignment = TextAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center, ToolTip = L.T("8 到 200 像素，按 Enter 套用") };
    readonly CheckBox outlineToggle = new() { Name = "EnableOutline", Content = L.T("描邊"), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
    readonly ComboBox strokeWidth = new() { Name = "StrokeWidth", ItemsSource = Enumerable.Range(1, 12), Width = 58, MinWidth = 58, ToolTip = L.T("描邊寬度（像素）") };
    readonly Slider feather = new() { Name = "Feather", Minimum = 0, Maximum = 64, Value = 10, Width = 138, IsSnapToTickEnabled = true, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBox widthInput = Pixels("WidthPixels"), edgeInput = Pixels("EdgePixels");
    readonly Border sampleStroke = new() { Width = 35, CornerRadius = new CornerRadius(4), Margin = new Thickness(7,0,0,0) };
    readonly StackPanel sizes = new() { Orientation = Orientation.Horizontal };
    static TextBox Pixels(string name) => new() { Name = name, Width = 44, MaxLength = 3, VerticalAlignment = VerticalAlignment.Center,
        TextAlignment = TextAlignment.Center, Padding = new Thickness(3), ToolTip = L.T("輸入像素，Enter 套用，Esc 取消") };
    (int multiplier,int offset) Units => tool switch
    {
        Tool.Highlight or Tool.Eraser => (4,0), Tool.Pixelate => (3,0), Tool.Blur => (2,0), Tool.Number => (2,24), _ => (1,0)
    };

    void AddAdjuster(StackPanel group, Slider slider, TextBox input)
    {
        slider.SmallChange = slider.TickFrequency = 1;
        slider.Width = 182; slider.Height = 32;
        slider.IsMoveToPointEnabled = true;
        void Step(int delta) => slider.Value = Math.Max(slider.Minimum, Math.Min(slider.Maximum, slider.Value + delta));
        Button ButtonFor(int delta)
        {
            var key = UI.Btn(delta < 0 ? "−" : "+", () => Step(delta), tip: delta < 0 ? L.T("減少一格") : L.T("增加一格"));
            key.Padding = new Thickness(1); key.Width = 29; key.Margin = new Thickness(3,0,3,0);
            return key;
        }
        group.Children.Add(ButtonFor(-1)); group.Children.Add(slider); group.Children.Add(ButtonFor(1));
        group.Children.Add(input); group.Children.Add(UI.Text("px",12,UI.Muted).Space(3,0,0,0));
        void ApplyPixels()
        {
            if (int.TryParse(input.Text, out int px))
            {
                var (unit,offset) = slider == thickness ? Units : (1,0);
                slider.Value = Math.Max(slider.Minimum,Math.Min(slider.Maximum, Math.Round((px-offset)/(double)unit,MidpointRounding.AwayFromZero)));
            }
            ShowWidth();
        }
        input.GotKeyboardFocus += (_,_) => input.SelectAll();
        input.LostKeyboardFocus += (_,_) => ApplyPixels();
        input.PreviewKeyDown += (_,e) =>
        {
            if (e.Key == Key.Escape) ShowWidth();
            else if (e.Key == Key.Enter) ApplyPixels();
            else if (e.Key is Key.Up or Key.Down) { Step(e.Key == Key.Up ? 1 : -1); e.Handled = true; return; }
            else return;
            e.Handled = true; slider.Focus();
        };
        group.PreviewMouseWheel += (_,e) => { Step(Math.Sign(e.Delta)); e.Handled = true; };
        slider.ValueChanged += (_,_) => { ShowWidth(); ApplyObjectStyle(); };
    }
    readonly TextBlock strokeUnit = UI.Text("px", 13, UI.Muted);
    readonly Border strokeSample = new() { Width = 18, Height = 18, CornerRadius = new CornerRadius(1), BorderThickness = new Thickness(1) };
    Button strokeColor = null!, customColor = null!;
    TextStyle typeStyle = new(), defaults = new();
    bool syncing;

    static StackPanel Group(string name) => new()
    {
        Name = name, Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(0, 2, 15, 2)
    };
    static Visibility When(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    void CreateOptions()
    {
        strokeSample.SetResourceReference(Border.BorderBrushProperty, "Inset");
        options.Children.Add(palette);
        options.Children.Add(penSize);
        options.Children.Add(lettering);
        options.Children.Add(stroke);
        options.Children.Add(blurEdge);
        foreach (string hex in new[] { "#E23A42", "#FCCC38", "#14AE8C", "#3386F2", "#101820", "#FFFFFF" })
        {
            var choice = D.ColorTranslator.FromHtml(hex);
            var pick = UI.Btn("", () => ChooseColor(choice), false, hex);
            pick.MinHeight=0;pick.Height=pick.Width = 26; pick.Padding = new Thickness(1); pick.Margin = new Thickness(1, 2, 1, 2);
            pick.Content = new Border { Width = 15, Height = 15, Background = UI.Brush(hex),
                BorderBrush = UI.Brush("#60000000"), BorderThickness = new Thickness(1) };
            swatches[choice] = pick; palette.Children.Add(pick);
        }
        customColor = UI.Btn(L.T("其他色"), () => PickColor(false));
        palette.Children.Add(customColor);
        customColor.ToolTip=L.T("選擇顏色，右鍵使用最近的自訂色");
        customColor.ContextMenuOpening+=(_,_)=>RecentMenu();
        RecentMenu();
        penSize.Children.Add(widthLabel.Space(0, 0, 8, 0));
        AddAdjuster(penSize,thickness,widthInput);
        penSize.Children.Add(sampleStroke);
        foreach (var (label,value) in new[] { (L.T("小"),4), (L.T("中"),12), (L.T("大"),22) })
        {
            var choice = UI.Btn(label, () => thickness.Value = value);
            choice.Margin = new Thickness(3,0,0,0); choice.Padding = new Thickness(6,2,6,2);
            sizes.Children.Add(choice);
        }
        penSize.Children.Add(sizes);
        blurEdge.Children.Add(UI.Text(L.T("邊緣柔化"), 13).Space(0, 0, 8, 0));
        AddAdjuster(blurEdge,feather,edgeInput);
        lettering.Children.Add(UI.Text(L.T("字型"), 13).Space(0, 0, 6, 0));
        lettering.Children.Add(family);
        lettering.Children.Add(UI.Text(L.T("字級"), 13).Space(12, 0, 5, 0));
        Button Adjust(int delta)
        {
            var b = UI.Btn(delta < 0 ? "−" : "+", () => Restyle(typeStyle with { Size = typeStyle.Size + delta }));
            b.Padding = new Thickness(6, 2, 6, 2);
            return b;
        }
        lettering.Children.Add(Adjust(-1)); lettering.Children.Add(fontSize); lettering.Children.Add(Adjust(1));
        fontSize.LostKeyboardFocus += (_, _) => ApplySize();
        family.SelectionChanged += (_, _) =>
        {
            if (!syncing && family.SelectedValue is string id) Restyle(typeStyle with { Family = id });
        };
        stroke.Children.Add(outlineToggle);
        strokeColor = UI.Btn("", () => PickColor(true), false, L.T("描邊顏色"));
        strokeColor.Content = strokeSample; strokeColor.Padding = new Thickness(5); strokeColor.Name = "StrokeColor";
        stroke.Children.Add(strokeColor);
        stroke.Children.Add(strokeWidth.Space(4, 0, 0, 0));
        stroke.Children.Add(strokeUnit.Space(5, 0, 0, 0));
        outlineToggle.Click += (_, _) => Restyle(typeStyle with { Outline = outlineToggle.IsChecked == true });
        strokeWidth.SelectionChanged += (_, _) =>
        {
            if (!syncing && strokeWidth.SelectedItem is int width) Restyle(typeStyle with { StrokeWidth = width });
        };
        stroke.Margin = new Thickness(0);
    }

    void ShowWidth()
    {
        var (unit,offset) = Units;
        int px = (int)thickness.Value * unit + offset;
        widthInput.Text = px.ToString();
        edgeInput.Text = ((int)feather.Value).ToString();
        widthInput.ToolTip = L.F("{0}–{1} px，每格 {2} px。Enter 套用，Esc 取消", thickness.Minimum*unit+offset, thickness.Maximum*unit+offset, unit);
        sampleStroke.Height = Math.Min(26,px);
        sampleStroke.Background = AsBrush(color);
        sampleStroke.Visibility = When(tool is Tool.Pen or Tool.Arrow or Tool.Line or Tool.Box or Tool.Ellipse or Tool.Highlight);
        sizes.Visibility = When(tool is Tool.Eraser or Tool.Pixelate or Tool.Blur);
        if (sizes.Visibility == Visibility.Visible)
        {
            string[] labels = tool == Tool.Blur ? [L.T("輕"), L.T("中"), L.T("強")] : [L.T("小"),L.T("中"),L.T("大")];
            for (int i = 0; i < 3; i++)
            {
                var key = (Button)sizes.Children[i]; key.Content = labels[i];
                UI.SetPrimary(key, thickness.Value == (i == 0 ? 4 : i == 1 ? 12 : 22));
            }
        }
    }

    void ShowOptions()
    {
        syncing = true;
        try
        {
            options.Visibility = When(tool != null && tool != Tool.Crop);
            palette.Visibility = When(tool is not (null or Tool.Eraser or Tool.Blur or Tool.Pixelate or Tool.Crop or Tool.Party));
            penSize.Visibility = When(tool is not (null or Tool.Text or Tool.Mask or Tool.Crop or Tool.Party));
            if(partyOptions!=null)partyOptions.Visibility=When(tool==Tool.Party && !pointer);
            lettering.Visibility = stroke.Visibility = When(tool == Tool.Text);
            blurEdge.Visibility = When(tool == Tool.Blur);
            if (tool is not Tool t || t==Tool.Party) return;
            if (t == Tool.Text)
            {
                family.ItemsSource ??= TextStyle.Families;
                LoadStyle(defaults);
                return;
            }
            var style = styles.GetValueOrDefault(t,ToolStyle.Default(t));
            color = D.Color.FromArgb(style.Argb);
            filled.IsChecked = style.Filled;
            if (t == Tool.Blur) feather.Value = style.Feather;
            thickness.Minimum = t switch { Tool.Eraser or Tool.Pixelate => 3, Tool.Blur => 2, _ => 1 };
            thickness.Value = style.Width;
            widthLabel.Text = t switch
            {
                Tool.Blur => L.T("模糊強度"), Tool.Pixelate => L.T("色塊大小"), Tool.Eraser or Tool.Number => L.T("直徑"), _ => L.T("粗細")
            };
            UpdateStyle(); ShowWidth();
        }
        finally { try { MatchObject(); } finally { syncing = false; } }
    }
    static readonly List<D.Color> recentColors=[];
    void RecentMenu()
    {
        var menu=customColor.ContextMenu??=new ContextMenu();
        menu.Items.Clear();
        if(recentColors.Count==0)menu.Items.Add(new MenuItem{Header=L.T("尚無自訂色"),IsEnabled=false});
        foreach(var c in recentColors)
        {
            var item=new MenuItem{Header=Swatches.Hex(c),Icon=new Border {Width=16,Height=16,Background=AsBrush(c)}};
            item.Click+=(_,_)=>ChooseColor(c);menu.Items.Add(item);
        }
    }
    void PickColor(bool border)
    {
        using var dialog = new F.ColorDialog { Color = border ? typeStyle.Stroke : color, FullOpen = true };
        if (dialog.ShowDialog() != F.DialogResult.OK) return;
        recentColors.Remove(dialog.Color);recentColors.Insert(0,dialog.Color);
        if(recentColors.Count>6)recentColors.RemoveAt(6);
        if (border) Restyle(typeStyle with { StrokeArgb = dialog.Color.ToArgb() });
        else ChooseColor(dialog.Color);
    }
    void ChooseColor(D.Color choice)
    {
        if (tool == Tool.Text) Restyle(typeStyle with { FillArgb = choice.ToArgb() });
        else if (tool is Tool t)
        {
            color = choice;
            UpdateStyle(); ApplyObjectStyle();
        }
        if (Typing) input.Focus();
    }
    static SolidColorBrush AsBrush(D.Color c) => new(Color.FromRgb(c.R, c.G, c.B));
    void UpdateStyle()
    {
        sampleStroke.Background = AsBrush(color);
        bool preset = false;
        foreach (var pair in swatches)
        {
            bool chosen = pair.Key.ToArgb() == color.ToArgb();
            preset |= chosen;
            UI.SetPrimary(pair.Value, chosen);
        }
        if (preset) UI.SetPrimary(customColor, false);
        else
        {
            var brush = AsBrush(color);
            customColor.Background = brush;
            customColor.Foreground = ShelfSkin.Ratio(brush, Brushes.Black) >= 4.5 ? Brushes.Black : Brushes.White;
        }
        if (Typing) PositionInput();
    }
    void ApplySize()
    {
        if (tool != Tool.Text || syncing) return;
        if (int.TryParse(fontSize.Text, out int px) && px is >= 8 and <= 200 && px != typeStyle.Size)
            Restyle(typeStyle with { Size = px });
        else fontSize.Text = typeStyle.Size.ToString();
    }
    void LoadStyle(TextStyle style)
    {
        bool prior = syncing;
        syncing = true;
        try
        {
            typeStyle = style;
            color = style.Fill;
            family.SelectedValue = style.Family;
            fontSize.Text = style.Size.ToString();
            outlineToggle.IsChecked = style.Outline;
            strokeWidth.SelectedItem = style.StrokeWidth;
            strokeSample.Background = AsBrush(style.Stroke);
            strokeUnit.Visibility = strokeWidth.Visibility = strokeColor.Visibility = When(style.Outline);
            UpdateStyle();
        }
        finally { syncing = prior; }
    }

    void RememberStyle()
    {
        if (defaults == typeStyle) return;
        try { store?.WriteTextStyle(typeStyle); defaults = typeStyle; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        { UI.Error(L.T("文字樣式無法儲存，請檢查本機資料夾。") + e.Message); }
    }

    internal void Restyle(TextStyle style)
    {
        if (syncing || tool != Tool.Text) return;
        style = style.Normalize();
        if (typeStyle == style) return;
        LoadStyle(style);
        if (Typing) return;
        if (doc.GetLabel(selected) is LabelMark label)
        {
            ReplaceLabel(label, label.Mark with { Style = style, Color = style.Fill });
            UpdateImage();
        }
        RememberStyle();
    }

    void ReplaceLabel(LabelMark label, Mark mark)
    {
        var changed = doc.GetLabel(label.Id, mark)!;
        var r = changed.Bounds;
        var correction = new D.Point(Compat.Clamp(r.Left, 0, Math.Max(0, bitmap.Width - r.Width)) - r.Left,
            Compat.Clamp(r.Top, 0, Math.Max(0, bitmap.Height - r.Height)) - r.Top);
        doc.ChangeLabel(label.Id, changed.Moved(correction, bitmap.Size));
    }
}
