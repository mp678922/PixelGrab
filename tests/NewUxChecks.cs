using System;
using System.Drawing;
using System.IO;
using System.Linq;
using PixelGrab;
using W = System.Windows;
using C = System.Windows.Controls;
using System.Windows.Controls.Primitives;

internal static partial class Checks
{
    static void CheckNewUx(string root, bool desktop)
    {
        static void Click(C.Button b) => b.RaiseEvent(new W.RoutedEventArgs(ButtonBase.ClickEvent));
        var store = new Storage(Path.Combine(root,"welcome-profile"));
        Check(store.FirstRun, "clean profile offers setup");
        var welcome = new Welcome(new Preferences(),TestStartup(root), store.Write);
        Capture(welcome,root,"welcome");
        Check(welcome.Copy.IsChecked == true && welcome.Print.IsChecked == true && welcome.Login.IsChecked == true
            && welcome.FocusShelf.IsChecked == false, "recommended defaults keep keyboard focus");
        var buttons = ((C.DockPanel)welcome.Content).Children.OfType<C.StackPanel>().Single();
        welcome.Copy.IsChecked = welcome.Keep.IsChecked = false;
        Click((C.Button)buttons.Children[1]);
        Check(store.FirstRun,"prevent silent loss when all output is off");
        Click((C.Button)buttons.Children[0]);
        Check(store.FirstRun, "trial never applies recommended settings");
        if (desktop)
        {
            var guided = new Welcome(new Preferences(),TestStartup(root),store.Write);
            guided.Login.IsChecked = false; guided.Sound.IsChecked = false;
            guided.ContentRendered += (_,_) => Click((C.Button)((C.StackPanel)((C.DockPanel)guided.Content).Children[0]).Children[1]);
            Check(guided.ShowDialog() == true && !store.Read().For(Mode.Region).CaptureSound &&
                !store.Read().For(Mode.All).CaptureSound && !TestStartup(root).Enabled, "apply welcome choices without login shortcut");
        }
        else store.Write(new Preferences());

        Check(!store.FirstRun, "existing settings skip setup");
        int last = -1;
        var panel = new ShelfPanel(new Preferences(),10,"",false,(button,i,large) =>
            button.Content = new C.Image { Source = new W.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/PixelGrab;component/ShelfSample.png")) },
            (action,i) => last=i);
        var tile = (C.Grid)panel.Tiles.Children[6];
        Click((C.Button)tile.Children[0]);
        Check(panel.Selected == 6 && last == -1,"single click selects without editing");
        foreach (C.Button action in panel.Actions.Children)
        {
            panel.Peek(2); last = -1; Click(action);
            Check(last == 6,"pinned screenshot used by " + W.Automation.AutomationProperties.GetName(action));
            panel.EndPeek();
        }
        var editor = new Editor(new Bitmap(480,320), new Preferences());
        var options = ((C.DockPanel)editor.Content).Children.OfType<C.WrapPanel>().Single();
        var group = options.Children.OfType<C.StackPanel>().Single(g => g.Name == "Width");
        var width = group.Children.OfType<C.Slider>().Single();
        var field = group.Children.OfType<C.TextBox>().Single();
        editor.Select(Tool.Blur);
        Capture(editor,root,"blur26");
        Check(width.IsMoveToPointEnabled && width.Width >= 180 && field.Text == "8", "blur shows effective pixel size");
        editor.Select(Tool.Eraser);
        Click(group.Children.OfType<C.Button>().Last());
        Check(field.Text == "20" && width.Value == 5,"stepper uses tool pixel scale");
        editor.Select(Tool.Line);
        editor.BeginGesture(new(35,35)); editor.EndGesture(new(200,35));
        editor.Select(null);
        editor.BeginGesture(new(75,35)); editor.EndGesture(new(75,35));
        var doc = editor.Document;
        int id = editor.SelectedId;
        var old = doc.GetObject(id)!.Mark.Width;
        var revision = doc.Revision;
        width.RaiseEvent(new DragStartedEventArgs(0,0) { RoutedEvent = Thumb.DragStartedEvent });
        width.Value = 6; width.Value = 9; width.Value = 14;
        Check(ReferenceEquals(doc.Revision,revision),"drag preview creates no history");
        width.RaiseEvent(new DragCompletedEventArgs(30,0,false) { RoutedEvent = Thumb.DragCompletedEvent });
        Check(doc.GetObject(id)!.Mark.Width == 14,"drag commits final value");
        doc.MoveHistory(false);
        Check(doc.GetObject(id)!.Mark.Width == old,"single undo restores original width");
        editor.Discard();
    }
}
