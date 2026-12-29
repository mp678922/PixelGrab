using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;

namespace PixelGrab;

internal static partial class UI
{
    public static ShelfSkin Skin { get; private set; } = ShelfSkin.Get(PixelColor.Matcha);

    public static void ApplyPalette(PixelColor color)
    {
        Skin = ShelfSkin.Get(color);
        if (initialized) Paint(Application.Current.Resources, Skin);
    }

    // Settings can override these resources locally until the user chooses Apply.
    internal static void Paint(ResourceDictionary resources, ShelfSkin skin)
    {
        resources["Paper"] = skin.Paper;
        resources["Face"] = skin.ButtonFace;
        resources["Line"] = skin.Line;
        resources["Header"] = skin.Header;
        resources["TitleInk"] = skin.Title;
        resources["Cat"] = skin.Cat;
        resources["Primary"] = skin.Primary;
        resources["OnPrimary"] = skin.OnPrimary;
        resources["Capture"] = skin.Capture;
        resources["OnCapture"] = skin.OnCapture;
        resources["Footer"] = skin.Footer;
        resources[Ink] = skin.Text;
        resources[Muted] = skin.Muted;
        resources[Accent] = skin.Accent;
        resources["Danger"] = skin.Danger;
        resources["Focus"] = skin.Check;
        resources["KeyCorner"] = new CornerRadius(3);
        resources["KeyOffset"] = new Thickness(0, 0, 2, 2);
        resources["KeyShadow"] = skin.Line;
        resources["KeyShade"] = Brush("#26000000");
        resources["KeyDepth"] = new Thickness(0, 0, 0, 2);
        resources["KeyFocus"] = skin.Check;
        resources["Inset"] = ShelfSkin.Mix(skin.Paper, skin.Text, .24);
        resources["GuideTint"] = new SolidColorBrush(skin.Primary.Color with { A = 42 });
        // A subtle pixel grid belongs to the workbench only, never to the image.
        var baseColor = ShelfSkin.Mix(skin.Line, skin.Header, .12);
        var dots = ShelfSkin.Mix(baseColor, Brushes.White, .10);
        var tile = new DrawingGroup();
        tile.Children.Add(new GeometryDrawing(baseColor, null, new RectangleGeometry(new Rect(0, 0, 16, 16))));
        tile.Children.Add(new GeometryDrawing(dots, null, new RectangleGeometry(new Rect(7, 7, 2, 2))));
        var bench = new DrawingBrush(tile)
        {
            TileMode = TileMode.Tile, ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, 16, 16)
        };
        bench.Freeze();
        resources["Workbench"] = bench;
    }

    static void StyleWindow(Window window)
    {
        bool framed = window is not (Shelf or MonitorBar);
        window.Style = (Style)Application.Current.FindResource(framed ? "PixelWindow" : "Surface");
        if (!framed) return;
        bool resize = window.ResizeMode is ResizeMode.CanResize or ResizeMode.CanResizeWithGrip;
        WindowChrome.SetWindowChrome(window, new WindowChrome
        {
            CaptionHeight = 36, ResizeBorderThickness = new Thickness(resize ? 5 : 0),
            GlassFrameThickness = new Thickness(0), CornerRadius = new CornerRadius(0),
            UseAeroCaptionButtons = false
        });
        void Bind(RoutedCommand command, Action<Window> action) =>
            window.CommandBindings.Add(new CommandBinding(command, (_, _) => action(window)));
        Bind(SystemCommands.CloseWindowCommand, w => w.Close());
        Bind(SystemCommands.MinimizeWindowCommand, SystemCommands.MinimizeWindow);
        Bind(SystemCommands.MaximizeWindowCommand, w =>
        {
            if (w.WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(w);
            else SystemCommands.MaximizeWindow(w);
        });
    }

    public static void Error(string message)
    {
        var app = Application.Current;
        if (app == null || app.Dispatcher.HasShutdownStarted || !app.Dispatcher.CheckAccess() ||
            app.TryFindResource("PixelWindow") == null)
        {
            MessageBox.Show(message, "PixelGrab", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var dialog = new Window { ResizeMode = ResizeMode.NoResize, SizeToContent = SizeToContent.Height };
        Surface(dialog, L.T("PixelGrab    /    提醒"), 410, double.NaN);
        if (app.Windows.OfType<Window>().FirstOrDefault(w => w.IsVisible && w.IsActive) is Window owner)
        {
            dialog.Owner = owner; dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(new ScrollViewer
        {
            MaxHeight = 260, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = Text(message, 14)
        });
        var ok = Btn(L.T("知道了"), dialog.Close, true);
        ok.IsDefault = ok.IsCancel = true; ok.HorizontalAlignment = HorizontalAlignment.Right;
        panel.Children.Add(ok.Space(0, 16, 0, 0));
        dialog.Content = panel;
        dialog.ShowDialog();
    }
}
