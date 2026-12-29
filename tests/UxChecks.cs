using System;
using System.Drawing;
using System.IO;
using System.Linq;
using PixelGrab;
using Mark = PixelGrab.EditorDocument.Mark;
using Controls = System.Windows.Controls;
using W = System.Windows;

internal static partial class Checks
{
    static void CheckShelfActions(Shelf shelf)
    {
        var gallery = ((ShelfPanel)shelf.Content).Gallery;
        var buttons = gallery.Children.OfType<Controls.Primitives.UniformGrid>().Single(g => g.Rows * g.Columns == 3);
        string[] names = ["複製", "編輯", "另存"];
        Check(buttons.Children.Count == names.Length, "three primary shelf actions");
        for (int i = 0; i < names.Length; i++)
        {
            var button = (Controls.Button)buttons.Children[i];
            var content = (Controls.StackPanel)button.Content;
            Check(content.Children[0] is Controls.Viewbox { ActualWidth: > 0, ActualHeight: > 0 }
                && content.Children[1] is Controls.TextBlock label && label.Text == names[i]
                && W.Automation.AutomationProperties.GetName(button) == names[i]
                && content.DesiredSize.Width <= button.ActualWidth && content.DesiredSize.Height <= button.ActualHeight,
                $"shelf icon, text, accessible name and fit {names[i]} at {shelf.Width}");
        }
    }

    static void CheckCloseProtection(string root)
    {
        var editor = new Editor(new Bitmap(440,250),new Preferences());
        editor.Show(); editor.Select(Tool.Box); editor.BeginGesture(new(5,5)); editor.EndGesture(new(150,90));
        bool seen = false;
        void Decide(string answer)
        {
            editor.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(() =>
            {
                var dialog = editor.OwnedWindows.OfType<W.Window>().FirstOrDefault(w => w.IsVisible);
                if (dialog == null) return;
                seen = true;
                if (answer == "繼續編輯") CaptureFrame(root, dialog, "pixel-confirm");
                var panel = ((Controls.StackPanel)dialog.Content).Children.OfType<Controls.WrapPanel>().Single();
                var button = panel.Children.OfType<Controls.Button>().Single(b => (string)b.Content == answer);
                button.RaiseEvent(new W.RoutedEventArgs(Controls.Primitives.ButtonBase.ClickEvent));
            }));
            editor.Close();
        }
        Decide("繼續編輯");
        Check(seen && editor.IsVisible && editor.NeedsProtection, "continue after unsaved close prompt");
        Decide("捨棄");
        Check(!editor.IsVisible, "discard only after explicit confirmation");
    }
    static void CheckReview(string root, Bitmap sample)
    {
        var store = new Storage(Path.Combine(root,"review"));
        var prefs = new Preferences { AutoCopyEdits = true, Folder = Path.Combine(root,"private-output") };
        prefs.Actions[Mode.Region] = Flow.Preset(3) with { Copy = false, Reveal = false, Save = true };
        store.Write(prefs);
        int sounds = 0;
        using var controller = new Controller(store, () => sounds++);
        var editor = controller.PrepareReview(sample,Mode.Region,"private");
        Check(editor.NeedsProtection && !store.History().Any() && !Directory.Exists(prefs.Folder),"nothing output before privacy confirmation");
        Capture(editor,root,"review");
        editor.Discard();
        Check(sounds == 0, "discarded capture is silent");
        Check(!store.History().Any() && !Directory.Exists(prefs.Folder), "discard privacy review without saving");
        var finished = controller.PrepareReview(sample,Mode.Region,"private");
        finished.BeginGesture(new(7,7)); finished.EndGesture(new(460,150));
        Check(sounds == 0, "waiting for review is silent");
        Check(!store.History().Any() && !Directory.Exists(prefs.Folder), "no automatic output when masking");
        finished.Commit();
        Check(sounds == 1, "one shutter on confirmation of multiple outputs");
        using var cached = Storage.Open(store.History().Single());
        using var file = Storage.Open(Directory.GetFiles(prefs.Folder).Single());
        Check(cached.GetPixel(10,10).ToArgb() == Color.Black.ToArgb() && file.GetPixel(10,10).ToArgb() == Color.Black.ToArgb()
            && sample.GetPixel(10,10).ToArgb() == Color.White.ToArgb(), "only redacted pixels written to history and export");
    }
    static void CheckRetry(string root, Bitmap sample)
    {
        var store = new Storage(Path.Combine(root, "retry"));
        var output = Path.Combine(root, "retry-files");
        var prefs = new Preferences { Folder = output };
        var flow = Flow.Preset(2) with { Copy = false, Reveal = false };
        store.Write(prefs);
        int sounds = 0;
        using var controller = new Controller(store, () => sounds++);
        var delivered = new System.Collections.Generic.HashSet<string>();
        // A file blocking the output folder forces a recoverable partial failure.
        File.WriteAllText(output, "blocked");
        Check(!controller.Output(sample,Mode.Region,"test",true,flow,delivered) && sounds == 0 && delivered.SetEquals(["保留"]),
            "history alone does not signal success when export fails");
        File.Delete(output);
        controller.Output(sample,Mode.Region,"test",true,flow,delivered);
        Check(sounds == 1, "successful retry plays the shutter");
        controller.Output(sample,Mode.Region,"test",true,flow,delivered);
        Check(sounds == 1, "duplicate delivery does not repeat the shutter");
        Check(store.History().Length == 1 && Directory.GetFiles(output).Length == 1, "retry skips successful history and file output");
        var muted = flow with { CaptureSound = false, Save = false };
        Check(controller.Output(sample, Mode.Region, "muted", requested: muted) && sounds == 1,
            "muted mode still delivers the image");
        using var silent = new Controller(new Storage(Path.Combine(root, "no-audio")), () => throw new InvalidOperationException());
        Check(silent.Output(sample, Mode.Region, "test", requested: muted with { CaptureSound = true }),
            "unavailable audio does not fail capture");
    }
    static void CheckObjects(string root)
    {
        var store = new Storage(Path.Combine(root, "versions"));
        var editor = new Editor(new Bitmap(500,300), new Preferences(), store: store);
        Capture(editor, root, "select-empty");
        var doc = editor.Document;
        void DragObject(int x, int y, int endX, int endY)
        {
            editor.BeginGesture(new(x,y)); editor.DragGesture(new(endX,endY)); editor.EndGesture(new(endX,endY));
        }
        Check(!editor.NeedsProtection, "unchanged original can close");
        editor.Select(Tool.Arrow); DragObject(30,30,170,120);
        Check(editor.NeedsProtection, "unsaved change protected");
        Check(!editor.TryCopy(_ => throw new IOException("busy")) && editor.NeedsProtection, "failed copy keeps unsaved edit");
        Check(editor.TryCopy(_ => {}) && !editor.NeedsProtection, "successful retry clears warning");
        editor.Select(null); DragObject(100,75,120,100);
        Check(editor.SelectedId == 0 && doc.GetObject(0)!.Mark.Origin == new Point(50,55), "select and move arrow");
        DragObject(190,145,235,142);
        Check(doc.GetObject(0)!.Mark.Path.Last() == new Point(235,142), "drag arrow endpoint");
        Capture(editor,root,"select-arrow");
        editor.DuplicateSelected();
        Check(editor.SelectedId == 1 && doc.GetObject(1)!.Mark.Origin == new Point(66,71), "duplicate object");
        editor.DeleteSelected();
        Check(doc.GetObject(1) == null && editor.NeedsProtection, "remove selected object");
        editor.KeepVersion(); editor.KeepVersion();
        Check(store.History().Length == 1 && !editor.NeedsProtection, "new version retained");
        editor.Move(false);
        Check(doc.GetObject(1) != null && editor.NeedsProtection, "undo past saved revision is protected");
        editor.Move(true);
        Check(!editor.NeedsProtection, "redo to saved revision closes safely");
        editor.Close();
        foreach (var tool in new[] { Tool.Box, Tool.Ellipse, Tool.Pixelate, Tool.Mask, Tool.Blur })
        {
            using var model = new EditorDocument(new Bitmap(400, 300));
            int id = model.Add(new Mark(tool,[new(30,40),new(180,190)],Color.Blue,4));
            var item = model.Pick(new(80,90))!;
            model.ChangeLabel(id,item.Drag(4,new(180,190),new(240,230),model.Image.Size));
            Check(model.GetObject(id)!.Bounds == new Rectangle(30,40,210,190), "resize object " + tool);
            model.Rotate();
            item = model.GetObject(id)!;
            var next = item.Moved(new(8, -5), model.Image.Size);
            model.ChangeLabel(id,next);
            Check(model.GetObject(id)!.Bounds.Location == new Point(item.Bounds.Left+8,item.Bounds.Top-5), "move after rotation " + tool);
        }
    }
}
