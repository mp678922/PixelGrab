using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PixelGrab;

internal sealed partial class Settings
{
    readonly TabControl tabs;
    readonly TabItem appearanceTab;
    internal void ShowAppearance() => tabs.SelectedItem = appearanceTab;

    void BuildAppearance(StackPanel page)
    {
        var colors = new UniformGrid { Columns = 4 };
        colors.SizeChanged+=(_,_)=>colors.Columns=colors.ActualWidth<490 ? 2 : 4;
        var preview = new Viewbox
        {
            Height = 254,
            Stretch = Stretch.Uniform,
            StretchDirection = StretchDirection.DownOnly,
            Margin = new Thickness(0, 10, 0, 0),
            IsHitTestVisible = false
        };
        var art = new BitmapImage(new Uri("pack://application:,,,/PixelGrab;component/ShelfSample.png"));
        var images = Enumerable.Range(0, 10).Select(i => new CroppedBitmap(art,
            i == 0 ? new Int32Rect(0, 0, 810, 365) : new Int32Rect((i - 1) * 90, 365, 90, 90))).ToArray();
        var title = new DockPanel();
        var caption = UI.Text(L.T("套用後，編輯器、截圖工具和其他視窗會一起換色。"), 13, UI.Muted).Space(2, 3, 0, 8);
        var sample = new Preferences();
        var reset = UI.Btn(L.T("恢復預設外觀"), () =>
        {
            value.PixelColor = PixelColor.Matcha; Update();
        });
        reset.FontSize = 12; reset.Padding = new Thickness(8, 2, 8, 2);
        UI.Dock(title, reset, Dock.Right);
        title.Children.Add(UI.Text(L.T("像素小舖配色"), 16, UI.Ink, true));
        page.Children.Add(title);
        page.Children.Add(caption);
        page.Children.Add(colors);
        page.Children.Add(preview);

        void Update()
        {
            UI.Paint(Resources, ShelfSkin.Get(value.PixelColor));
            for (int i = 0; i < colors.Children.Count; i++)
            {
                var choice = (Button)colors.Children[i];
                bool active = i == (int)value.PixelColor;
                UI.SetPrimary(choice, active);
                choice.FontWeight = active ? FontWeights.Bold : FontWeights.Normal;
                AutomationProperties.SetItemStatus(choice, active ? L.T("已選取") : "");
                var label = (StackPanel)((Viewbox)choice.Content).Child;
                label.Children[2].Visibility = active ? Visibility.Visible : Visibility.Collapsed;
            }
            sample.PixelColor = value.PixelColor;
            preview.Child = new ShelfPanel(sample, 10, L.T("810 × 365 px  ·  已複製"), false, (b, index, large) =>
            {
                b.Content = new Image { Source = images[index], Stretch = large ? Stretch.Uniform : Stretch.UniformToFill };
            })
            { Width = 548, Height = 422 };
        }
        Button Choice(string name, FrameworkElement swatch, Action select)
        {
            var b = UI.Btn("", select);
            b.ToolTip = name; b.FontSize = 13;
            AutomationProperties.SetName(b, name);
            b.Padding = new Thickness(2, 5, 2, 5);
            var panel = new StackPanel { Orientation = Orientation.Horizontal };
            panel.Children.Add(swatch.Space(0, 0, 6, 0));
            panel.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center });
            panel.Children.Add(new TextBlock { Text = "✓", Margin = new Thickness(3,0,0,0), VerticalAlignment = VerticalAlignment.Center });
            b.Content = new Viewbox { Child = panel, StretchDirection = StretchDirection.DownOnly };
            return b;
        }
        foreach (PixelColor color in Compat.Values<PixelColor>())
        {
            var skin = ShelfSkin.Get(color);
            var chips = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            foreach (var brush in new[] { skin.Header, skin.Paper, skin.Primary })
                chips.Children.Add(new Border { Width = 8, Height = 15, Background = brush });
            colors.Children.Add(Choice(skin.Name, new Border
            {
                BorderBrush = skin.Line,
                BorderThickness = new Thickness(1),
                Child = chips,
                VerticalAlignment = VerticalAlignment.Center
            }, () =>
            {
                value.PixelColor = color; Update();
            }));
        }
        Update();
    }
}
