using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;

namespace PixelGrab;

internal sealed record ToolStyle(int Argb, int Width, int Feather = 10, bool Filled = false)
{
    internal static ToolStyle Default(Tool t) => new((t switch
    {
        Tool.Highlight => D.Color.Gold, Tool.Mask => D.Color.Black, _ => D.Color.FromArgb(226,58,66)
    }).ToArgb(),4);
    internal ToolStyle Normalize() => this with { Argb = Argb | unchecked((int)0xFF000000),
        Width = Compat.Clamp(Width,1,24), Feather = Compat.Clamp(Feather,0,64) };
}
internal sealed partial class Editor
{
    readonly Dictionary<Tool,ToolStyle> styles;
    readonly HashSet<Tool> pending = [];
    readonly System.Windows.Threading.DispatcherTimer saveStyles = new() { Interval = TimeSpan.FromMilliseconds(350) };
    bool sliding;
    readonly Ellipse brushRing = new() { IsHitTestVisible = false, Stroke = Brushes.White, StrokeThickness = 1, Visibility = Visibility.Collapsed };
    readonly Ellipse brushEdge = new() { IsHitTestVisible = false, Stroke = Brushes.Black, StrokeThickness = 3, Visibility = Visibility.Collapsed };
    readonly Dictionary<Button,string> menus = [];
    void ToolMenu(UniformGrid tools, string caption, params Tool[] members)
    {
        var menu = new ContextMenu { Placement = PlacementMode.Bottom, MinWidth = 144 };
        var btn = EditorIcons.Button(names[(int)members[0]], () => menu.IsOpen = true,
            tip: string.Join("、",members.Select(m => names[(int)m])), vertical: true);
        menus[btn] = caption;
        menu.PlacementTarget = btn;
        btn.ContextMenu = menu;
        foreach (var t in members)
        {
            var item = new MenuItem { Header = names[(int)t], Padding = new Thickness(6,7,8,7), Tag = t };
            item.Icon = EditorIcons.Icon(names[(int)t],item,17);
            item.Click += (_,_) => Select(t);
            menu.Items.Add(item); buttons[t] = btn;
        }
        tools.Children.Add(btn);
    }
    void Toolbar(UniformGrid tools)
    {
        void Place(Tool t)
        {
            var b = EditorIcons.Button(names[(int)t], () => Select(!pointer && tool == t ? null : t), vertical:true);
            buttons[t] = b; tools.Children.Add(b);
        }
        Place(Tool.Pen); Place(Tool.Highlight); Place(Tool.Eraser); Place(Tool.Arrow);
        ToolMenu(tools,L.T("圖形"), Tool.Box,Tool.Ellipse,Tool.Line);
        Place(Tool.Text); Place(Tool.Number);
        ToolMenu(tools,L.T("隱私"),Tool.Mask,Tool.Pixelate,Tool.Blur);
        Place(Tool.Crop);
        foreach(var key in tools.Children.OfType<Button>())
        {
            key.Resources["KeyOffset"]=new Thickness(0);
            key.Resources["KeyShadow"]=Brushes.Transparent;
            key.Resources["KeyDepth"]=new Thickness(0);
            key.MouseEnter+=(_,_)=>{if(key.BorderThickness.Top==0)key.Resources["KeyOffset"]=new Thickness(0,0,0,2);};
            key.MouseLeave+=(_,_)=>key.Resources["KeyOffset"]=new Thickness(0);
        }
        saveStyles.Tick += (_,_) => FlushStyles();
        Closed += (_,_) => FlushStyles();
        foreach (var slider in new[] { thickness, feather })
        {
            slider.AddHandler(Thumb.DragStartedEvent,new DragStartedEventHandler((_,_) => { sliding = true; lastSliderPreview = 0; }));
            slider.AddHandler(Thumb.DragCompletedEvent,new DragCompletedEventHandler((_,_) =>
            {
                sliding = false;
                var previous = doc.Revision;
                ApplyObjectStyle();
                if (lastSliderPreview != 0 && ReferenceEquals(previous,doc.Revision)) UpdateImage();
            }));
        }
        overlay.Children.Add(brushEdge); overlay.Children.Add(brushRing);
        image.MouseLeave += (_,_) => brushRing.Visibility = brushEdge.Visibility = Visibility.Collapsed;
    }
    void SetButtons(Tool? t)
    {
        foreach (var b in buttons.Values.Distinct().Concat(new[]{pointerButton}))
        {
            bool active = t is Tool key ? buttons[key] == b : b==pointerButton;
            UI.SetPrimary(b,active);
            bool divider=b==buttons[Tool.Arrow] || b==buttons[Tool.Mask];
            b.Resources["KeyDepth"]=active?new Thickness(0,2,0,0):new Thickness(0);
            b.Resources["KeyOffset"]=new Thickness(0);
            b.BorderThickness=active?new Thickness(1.5):new Thickness(divider?1:0,0,0,0);
            if(!active){b.Background=Brushes.Transparent;b.BorderBrush=UI.Skin.Footer;}
            else b.BorderBrush=UI.Skin.Line;
            if (!menus.TryGetValue(b, out var label)) continue;
            var caption = active ? names[(int)t!.Value] : label;
            var panel = (StackPanel)b.Content;
            panel.Children.RemoveAt(0);
            panel.Children.Insert(0,EditorIcons.Icon(active ? caption : label == L.T("圖形") ? L.T("矩形") : L.T("遮蔽"),b,22));
            ((TextBlock)panel.Children[1]).Text = caption + " ▾";
            System.Windows.Automation.AutomationProperties.SetName(b,caption);
            foreach (MenuItem item in b.ContextMenu.Items) item.IsChecked = t == (Tool)item.Tag;
        }
        brushRing.Visibility = brushEdge.Visibility = Visibility.Collapsed;
    }
    void BrushPreview(Point at)
    {
        if (pointer || tool is not (Tool.Pen or Tool.Highlight or Tool.Eraser)) return;
        double size = Math.Max(3, thickness.Value * scale * (tool == Tool.Pen ? 1 : 4));
        foreach (var ring in new[] { brushEdge, brushRing })
        {
            ring.Visibility = Visibility.Visible; ring.Width = ring.Height = size;
            Canvas.SetLeft(ring,at.X-size/2); Canvas.SetTop(ring,at.Y-size/2);
        }
    }
    void RememberTool()
    {
        if (syncing || tool is not Tool t || t is Tool.Text or Tool.Crop) return;
        var style = new ToolStyle(color.ToArgb(),(int)thickness.Value,t == Tool.Blur ? (int)feather.Value : 10,
            t is Tool.Box or Tool.Ellipse && filled.IsChecked == true);
        if (styles.TryGetValue(t, out var saved) && saved == style) return;
        styles[t] = style;
        if (store == null) return;
        pending.Add(t); saveStyles.Stop(); saveStyles.Start();
    }
    void FlushStyles()
    {
        saveStyles.Stop();
        if (pending.Count == 0 || store == null) return;
        try
        {
            var merged = store.ReadTools();
            foreach (Tool t in pending) merged[t] = styles[t];
            store.WriteTools(merged); pending.Clear();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        { UI.Error(L.T("工具偏好無法儲存。") + e.Message); }
    }
}
