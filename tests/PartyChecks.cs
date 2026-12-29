using System;
using System.Drawing;
using System.Linq;
using PixelGrab;
using Mark=PixelGrab.EditorDocument.Mark;
internal static partial class Checks
{
    static void CheckParty()
    {
        using var paper=new Bitmap(240,148);
        using(var g=Graphics.FromImage(paper)){
            g.Clear(Color.AliceBlue);
            for(int i=0;i<240;i+=8)g.DrawLine(Pens.Navy,i,0,i,147);
        }
        bool Same(Bitmap a,Bitmap b){
            for(int y=0;y<a.Height;y++)for(int x=0;x<a.Width;x++)
                if(a.GetPixel(x,y)!=b.GetPixel(x,y))return false;
            return true;
        }
        foreach(var kind in new[]{PartyKind.Drink,PartyKind.Brush,PartyKind.Warp,PartyKind.Eyes,PartyKind.Cat,PartyKind.Drama})
        {
            int variants=kind switch{PartyKind.Drink=>1,PartyKind.Warp=>4,PartyKind.Eyes or PartyKind.Brush=>6,_=>8};
            for(int i=0;i<variants;i++){
                using var doc=new EditorDocument((Bitmap)paper.Clone());
                doc.Add(new Mark(Tool.Party,[new(40,36),new(145,120)],Color.Empty,kind==PartyKind.Drink?4:72,Art:new(kind,i,135,Sign:"喵")));
                using var replay=doc.Replay(doc.Recipe);
                Check(!Same(doc.Image,paper) && Same(doc.Image,replay),"party replay "+kind+i);
            }
        }
        var editor=new Editor((Bitmap)paper.Clone(),new Preferences());
        editor.ToggleParty(true);
        var view=(System.Windows.FrameworkElement)editor.Content;
        view.Measure(new(720,480));view.Arrange(new(0,0,720,480));view.UpdateLayout();
        var d=editor.Document;
        editor.ChooseParty(PartyKind.Eyes);
        editor.BeginGesture(new(80,80));editor.BeginGesture(new(100,70));
        Check(d.Recipe.Length==1 && d.Pick(new(80,80))?.Handles.Length==8,"two-click eyes resizable");
        Check(d.GetObject(0)?.Bounds.Size==new Size(48,48) && d.Image.GetPixel(80,80).ToArgb()==Color.White.ToArgb(),"one eye with a single offset pupil");
        editor.BeginGesture(new(126,80));editor.BeginGesture(new(106,80));
        Check(d.GetObject(1)?.Mark.Art?.GazeX<0 && d.GetObject(0)?.Mark.Art?.GazeX>0,"adjacent eyes look independently");
        editor.Move(false);
        Check(d.Recipe.Length==1 && d.GetObject(0)?.Mark.Art?.GazeX>0,"undo just one eye");
        editor.ChooseParty(PartyKind.Cat);
        editor.BeginGesture(new(165,80));
        editor.Select(null);editor.BeginGesture(new(165,80));editor.EndGesture(new(180,80));
        Check(d.GetObject(1)?.Bounds.X>113,"party sticker moves");
        editor.Stampede();
        Check(d.Recipe.Length==10,"eight separate cats");
        editor.Move(false);Check(d.Recipe.Length==2,"one undo for cat rush");
        editor.Move(true);editor.ToggleParty(false);
        Check(d.Recipe.Length==10 && !editor.PartyMode,"party survives mode switch");
        editor.ChooseParty(PartyKind.Warp);
        editor.BeginGesture(new(96,60));editor.DragGesture(new(138,64));editor.EndGesture(new(150,64));
        Check(d.Recipe.Length==11,"localized warp preview and commit");
        editor.ChooseParty(PartyKind.Brush);
        editor.BeginGesture(new(3,5));editor.DragGesture(new(60,35));editor.CancelGesture();
        Check(d.Recipe.Length==11,"cancel sprinkle brush");
        editor.ChooseParty(PartyKind.Drama);editor.BeginGesture(new(10,10));editor.EndGesture(new(100,90));
        editor.ChooseParty(PartyKind.Drink);editor.BeginGesture(new(20,20));
        editor.RandomParty();
        using var final=d.Replay(d.Recipe);
        Check(d.Recipe.Length==14 && Same(final,d.Image),"party effects stack and replay");
        editor.Discard();
    }
}
