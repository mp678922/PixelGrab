using System;
using System.Linq;
using System.Drawing;
using System.IO;
using PixelGrab;
using W=System.Windows;
using C=System.Windows.Controls;
internal static partial class Checks
{
    static void CheckPhotoActions(string root,Bitmap sample,bool desktop)
    {
        Check(Selection.Slide(new(40,40),new(100,100),new(55,80),new(300,200))==new Point(0,20),
            "76 moving selection clamps its origin");
        Check(Selection.Slide(new(130,150),new(30,40),new(290,190),new(300,200))==new Point(300,200),
            "76 reverse drag clamped without changing dimensions");
        var store=new Storage(Path.Combine(root,"photo85"));
        var prefs=Preferences.Fresh();
        var a=store.Add(sample);
        using var alt=new Bitmap(sample);
        using(var g=Graphics.FromImage(alt))
        {
            g.Clear(Color.LightBlue);g.FillEllipse(Brushes.DarkSlateBlue,30,20,100,100);
            using var font=new Font("Consolas",28);
            g.DrawString("PixelGrab",font,Brushes.DarkSlateBlue,150,52);
        }
        var b=store.Add(alt);
        using(var side=Shelf.Join([a,b],false))
            Check(side.Width==sample.Width*2 && side.Height==sample.Height && side.GetPixel(sample.Width+70,70).ToArgb()==alt.GetPixel(70,70).ToArgb(),"82 horizontal original pixels and order");
        using(var small=new Bitmap(100,60))
        {
            var c=store.Add(small);
            using var stack=Shelf.Join([b,c],true);
            Check(stack.Height==alt.Height+60 && stack.Width==alt.Width && stack.GetPixel(120,alt.Height+1).A==0,"82 vertical transparent padding for unlike widths");
        }
        var saved=Shelf.SaveSet([a,b,a],Path.Combine(root,"batch"));
        Check(saved.Distinct().Count()==3 && saved.All(File.Exists) && File.ReadAllBytes(saved[1]).SequenceEqual(File.ReadAllBytes(b)),"82 separate PNG copies never overwrite");
        Check(Shelf.Pixels(new W.Rect(.25,.25,.5,.5),800,600)==new Rectangle(200,150,400,300),"79 preview selection maps to original pixels");
        Check(Shelf.Pixels(new W.Rect(.999,.99,.01,.05),100,200)==new Rectangle(99,198,1,2),"79 crop at bottom right clamps to valid pixels");
        Check(PinWindow.Snap(-1909,12,-1920,-1400)==-1920 && PinWindow.Snap(42,10,12,70)==42,"80 snap only near boundaries");
        var shelf=new Shelf(store,prefs,_=>{},()=>{},_=>{});
        var panel=(ShelfPanel)shelf.Content;
        panel.SelectPhoto(2);panel.TogglePick(1);
        Check(panel.Multiple && panel.Picks.SequenceEqual(new[]{2,1}),"82 ordered multiselect");
        Capture(shelf,root,"multi82");
        shelf.Width=340;Capture(shelf,root,"narrow82");shelf.Width=548;
        panel.TogglePick(0);panel.TogglePick(2);
        Check(panel.Picks.SequenceEqual(new[]{1,0}) && panel.Selected==1,"82 deselecting anchor selects remaining photo");
        Check(panel.CancelExtra() && !panel.Multiple && panel.Selected==1,"82 Escape leaves ordinary selection");
        var editor=new Editor(new Bitmap(sample),prefs);
        editor.Select(Tool.Number);
        editor.BeginGesture(new(44,55));editor.EndGesture(new(44,55));
        editor.BeginGesture(new(92,55));editor.EndGesture(new(92,55));
        Check(editor.Document.NextNumber==3 && !editor.StepBrush(120),"81 sequential numbers and scroll isolation");
        Capture(editor,root,"numbers81");
        editor.Select(Tool.Pen);
        Check(editor.StepBrush(120),"81 wheel resizes brush");
        editor.Discard();
        if(desktop)
        {
            var limits=new Rectangle(0,0,900,460);
            foreach(var edge in new[]{new Point(0,0),new Point(899,0),new Point(899,459),new Point(0,459)})
                Check(limits.Contains(Selection.HintPosition(edge,limits,Rectangle.Empty,415,40)),"85 shortcut hint stays on screen "+edge);
            Check(!Selection.HintPosition(new Point(100,120),limits,new Rectangle(100,120,460,260),300,40).IntersectsWith(new Rectangle(100,120,460,260)),
                "85 hint clears reverse selection");
            using(var sheet=new Bitmap(650,260))
            using(var g=Graphics.FromImage(sheet))
            {
                g.Clear(Color.FromArgb(210,219,214));
                int held=0;
                using var hint=new Selection(Mode.Region,sample,new Rectangle(-15000,-15000,540,168)){ScreenShortcut="PrtSc",Held=k=>held==k};
                hint.PreviousArea=new Rectangle(-14970,-14970,90,50);
                var chosen=hint.Choose();
                void Row(int y)
                {
                    var box=hint.PaintHint(g,new Rectangle(10,y+4,630,38));
                    Check(box.Width>=100 && box.Width<630,"85 shortcut chip width "+y);
                    Check(Enumerable.Range(box.Left+10,70).Any(x=>Enumerable.Range(box.Top+8,18).Any(v=>sheet.GetPixel(x,v).GetBrightness()<.4f)),
                        "85 capture label glyphs visible "+y);
                }
                Row(0);
                SendMessage(hint.Handle,0x201,1,20|20<<16);
                SendMessage(hint.Handle,0x200,1,350|120<<16);
                Row(52);held=17;Row(104);held=18;Row(156);held=32;Row(208);
                hint.Close();sheet.Save(Path.Combine(root,"hint85.png"));
            }
            using(var test=new Selection(Mode.Region,sample,new Rectangle(-15000,-15000,540,168)){Held=k=>k==32})
            {
                var area=test.Choose();
                SendMessage(test.Handle,0x201,1,20|20<<16);
                SendMessage(test.Handle,0x200,1,130|80<<16);
                SendMessage(test.Handle,0x200,1,150|90<<16);
                SendMessage(test.Handle,0x202,0,150|90<<16);
                Check(area.IsCompleted && area.Result==new Rectangle(40,30,110,60),"76 space moves native overlay with constant dimensions");
            }
            foreach(int code in new[]{17,18})
            {
                bool held=false;
                using var test=new Selection(Mode.Region,sample,new Rectangle(-15000,-15000,540,168),true){Held=k=>held && k==code};
                var area=test.Choose();held=true;
                Drag(test.Handle,20,20,130,80);
                Check(area.IsCompleted && test.DirectEdit==(code==17) && test.PinRequested==(code==18),"76 release modifier chooses exactly one action "+code);
            }
            shelf.Reveal();panel.TogglePick(2);
            shelf.PrepareCapture();
            store.Add(sample);
            Check(!shelf.Present("合成截圖",null,true,true) && panel.Multiple && shelf.Content==panel,"82 capture keeps active multi-selection");
            shelf.EndCapture();shelf.ShowRecent();
            var viewer=shelf.Compare(a,b);Capture(viewer,root,"compare83");viewer.Close();
            var pin=new PinWindow(Images.Source(alt),false);
            pin.Show();pin.RestoreSize();
            Check(pin.Picture.Source.Width==alt.Width && store.History().Length==4,"80 direct pin does not create a history file");
            pin.Close();
            using var overlay=new Selection(Mode.Region,sample,new Rectangle(-15000,-15000,540,168));
            overlay.PreviousArea=new Rectangle(-14950,-14950,150,110);
            var task=overlay.Choose();
            SendMessage(overlay.Handle,0x312,90,0);
            Check(task.IsCompleted && task.Result==new Rectangle(50,50,150,110),"77 reuse previous screen coordinates in the new frozen frame");
        }
        shelf.Exiting=true;shelf.Close();
    }
}
