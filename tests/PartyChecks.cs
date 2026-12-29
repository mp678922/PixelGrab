using System;
using System.Drawing;
using System.Linq;
using PixelGrab;
using Mark=PixelGrab.EditorDocument.Mark;
internal static partial class Checks
{
    static void CheckParty(bool desktop,string root)
    {
        using(var proof=new Bitmap(896,336)){
            using(var g=Graphics.FromImage(proof))g.Clear(Color.FromArgb(128,176,164));
            var distinct=new System.Collections.Generic.HashSet<string>();
            for(int i=0;i<21;i++){
                using var tile=new Bitmap(32,32);
                using(var g=Graphics.FromImage(tile))PartySprites.Draw(g,i,0,0,32,32);
                if(i>=PartySprites.Effects && i<PartySprites.Bills){
                    int opacity=0,soft=0;
                    for(int py=0;py<32;py++)for(int px=0;px<32;px++){
                        int alpha=tile.GetPixel(px,py).A;
                        opacity+=alpha;
                        if(alpha>0 && alpha<255)soft++;
                    }
                    Check(soft>0 && opacity<32*32*255*.45,"party effect preserves transparency "+i);
                }
                using var data=new System.IO.MemoryStream();
                tile.Save(data,System.Drawing.Imaging.ImageFormat.Png);
                Check(tile.GetPixel(0,0).A==0 && distinct.Add(Convert.ToBase64String(data.ToArray())),"distinct transparent party art "+i);
                int x=i%8*112+8,y=i/8*112+8;
                if(i<16){
                    int inset=i==15?24:0;
                    new PartyArt(i<8?PartyKind.Cat:PartyKind.Drama,i%8,0).Paint(proof,[new(x,y+inset),new(x+96,y+96-inset)],96);
                }else{
                    using var g=Graphics.FromImage(proof);
                    PartySprites.Draw(g,i,x,y,96,96);
                }
            }
            new PartyArt(PartyKind.Brush,5,37).Paint(proof,[new(610,280),new(860,280)],68);
            proof.Save(System.IO.Path.Combine(root,"party100.png"),System.Drawing.Imaging.ImageFormat.Png);
        }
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
        using(var proof=new Bitmap(8*132,3*132)){
            int[] hues=[0xffae00,0xffcc00,0xff6316,0xff273e,0xffbd00,0x3294ff,0xff387d,0xfa2444];
            for(int row=0;row<3;row++)for(int i=0;i<8;i++){
                int x=i*132,y=row*132;
                using(var g=Graphics.FromImage(proof)){
                    using var bg=new SolidBrush(row==0?Color.White:row==1?Color.Black:Color.FromArgb(hues[i]|unchecked((int)0xff000000)));
                    g.FillRectangle(bg,x,y,132,132);
                }
                int inset=i==7?34:0;
                var mark=new Mark(Tool.Party,[new(x+6,y+6+inset),new(x+126,y+126-inset)],Color.Empty,120,Art:new(PartyKind.Drama,i,0));
                mark.Adapt(proof).Paint(proof,proof);
            }
            var gold=proof.GetPixel(132,264);
            int visible=0;
            for(int y=280;y<375;y++)for(int x=132+58;x<132+74;x++){
                var ray=proof.GetPixel(x,y);
                if(gold.G-ray.G>18)visible++;
            }
            Check(visible>125,"warm gradient keeps light rays visible against yellow");
            proof.Save(System.IO.Path.Combine(root,"adaptive.png"),System.Drawing.Imaging.ImageFormat.Png);
        }
        using(var bg=new Bitmap(240,120)){
            using(var g=Graphics.FromImage(bg)){g.Clear(Color.White);g.FillRectangle(Brushes.Black,120,0,120,120);}
            using var doc=new EditorDocument((Bitmap)bg.Clone());
            Mark crown=new(Tool.Party,[new(0,0),new(120,120)],Color.Empty,120,Art:new(PartyKind.Drama,4,0));
            doc.Add(crown);
            var first=doc.GetObject(0)!.Mark;
            var moved=first with {Path=[new(120,0),new(240,120)]};
            using var preview=doc.PreviewLabel(0,moved);
            doc.ChangeLabel(0,moved);
            var second=doc.GetObject(0)!.Mark;
            Check(first.Art?.Tone!=null && second.Art?.Tone!=first.Art.Tone && Same(preview,doc.Image),"moving a sticker resamples underlay before committing");
            using var white=new Bitmap(120,120);using var black=new Bitmap(120,120);
            first.Paint(white,white);(second with {Path=crown.Path}).Paint(black,black);
            Check(!Same(white,black),"light and dark backgrounds produce different colors");
            var levels=new System.Collections.Generic.HashSet<byte>();
            for(int y=0;y<120;y++)for(int x=0;x<120;x++)levels.Add(white.GetPixel(x,y).A);
            Check(levels.Count>30,"smooth halo on white");
            using var frame=new EditorDocument(new Bitmap(120,120));
            using var replay=frame.Replay([first]);
            Check(Same(white,replay),"GIF replay retains sampled color over a different background");
            doc.Duplicate(0,crown);
            Check(doc.GetObject(1)!.Mark.Art!.Tone!=null,"copied sticker adapts independently");
            var timer=System.Diagnostics.Stopwatch.StartNew();
            for(int i=0;i<128;i++)crown.Adapt(bg).Paint(white,white);
            Console.WriteLine("128 adapt and render passes (ms): "+timer.ElapsedMilliseconds);
        }
        foreach(var kind in new[]{PartyKind.Drink,PartyKind.Brush,PartyKind.Warp,PartyKind.Eyes,PartyKind.Cat,PartyKind.Drama})
        {
            int variants=kind switch{PartyKind.Drink=>1,PartyKind.Warp=>4,PartyKind.Eyes=>PartyEyes.Names.Length,PartyKind.Brush=>6,_=>8};
            for(int i=0;i<variants;i++){
                using var doc=new EditorDocument((Bitmap)paper.Clone());
                doc.Add(new Mark(Tool.Party,[new(40,36),new(145,120)],Color.Empty,kind==PartyKind.Drink?4:72,Art:new(kind,i,135,Sign:"喵")));
                using var replay=doc.Replay(doc.Recipe);
                Check(!Same(doc.Image,paper) && Same(doc.Image,replay),"party replay "+kind+i);
            }
        }
        Check(PartyEyes.Names.Length==6 && PartyEyes.Names[PartyEyes.Heart]=="愛心眼","six eye styles and heart surprise");
        using(var sheet=new Bitmap(6*48,3*48)){
            for(int i=0;i<6;i++){
                using var eye=new Bitmap(48,48);
                var art=new PartyArt(PartyKind.Eyes,i,0);
                art.Paint(eye,[Point.Empty,new(48,48)],48);
                using var side=new Bitmap(48,48);
                (art with {GazeX=10}).Paint(side,[Point.Empty,new(48,48)],48);
                bool symmetric=true;
                for(int y=0;y<48;y++)for(int x=0;x<24;x++)
                    symmetric &= eye.GetPixel(x,y).A==eye.GetPixel(47-x,y).A;
                Check(symmetric && !Same(eye,side),"symmetric eye silhouette and movable pupil "+i);
                for(int row=0;row<3;row++){
                    int x=i*48,y=row*48;
                    (art with {GazeX=row==0?0:row==1?7:-7,GazeY=row==0?0:row==1?-4:4})
                        .Paint(sheet,[new(x,y),new(x+48,y+48)],48);
                }
            }
            sheet.Save(System.IO.Path.Combine(root,"eyes102.png"),System.Drawing.Imaging.ImageFormat.Png);
            var clockEyes=System.Diagnostics.Stopwatch.StartNew();
            for(int i=0;i<600;i++)
                new PartyArt(PartyKind.Eyes,i%6,0,i%21-10,0).Paint(sheet,[Point.Empty,new(48,48)],48);
            Console.WriteLine("600 eye renders (ms): "+clockEyes.ElapsedMilliseconds);
        }
        var editor=new Editor((Bitmap)paper.Clone(),new Preferences());
        editor.ToggleParty(true);
        var view=(System.Windows.FrameworkElement)editor.Content;
        view.Measure(new(720,480));view.Arrange(new(0,0,720,480));view.UpdateLayout();
        var d=editor.Document;
        editor.ChooseParty(PartyKind.Eyes);
        editor.BeginGesture(new(80,80));editor.BeginGesture(new(100,70));
        Check(d.Recipe.Length==1 && d.Pick(new(80,80))?.Handles.Length==8,"two-click eyes resizable");
        Check(d.GetObject(0)?.Bounds.Size==new Size(48,48) && d.Image.GetPixel(80,80).ToArgb()==Color.FromArgb(255,252,246).ToArgb(),"one eye with a single offset pupil");
        editor.BeginGesture(new(126,80));editor.BeginGesture(new(106,80));
        Check(d.GetObject(1)?.Mark.Art?.GazeX<0 && d.GetObject(0)?.Mark.Art?.GazeX>0,"adjacent eyes look independently");
        var prior=d.Revision;
        Check(editor.StartAim(),"group gaze available");
        editor.Aim(new(214,45),false);
        Check(prior==d.Revision,"group gaze preview leaves edits untouched");
        editor.Aim(new(214,45),true);
        Check(d.GetObject(1)?.Mark.Art?.GazeX>0 && d.GetObject(0)?.Mark.Art?.GazeX>0,"group gaze commit");
        editor.Move(false);
        editor.BeginGesture(new(80,80),2);editor.BeginGesture(new(12,90));
        Check(d.GetObject(0)?.Mark.Art?.GazeX<0 && d.GetObject(1)?.Mark.Art?.GazeX<0,"double-click re-aim one eye");
        editor.Move(false);
        editor.Move(false);
        Check(d.Recipe.Length==1 && d.GetObject(0)?.Mark.Art?.GazeX>0,"undo just one eye");
        editor.ChooseParty(PartyKind.Cat);
        editor.BeginGesture(new(165,80));
        Check(d.GetObject(1)?.Bounds.Size==new Size(32,32),"default cat at native resolution");
        editor.Select(null);editor.BeginGesture(new(165,80));editor.EndGesture(new(180,80));
        Check(d.GetObject(1)?.Bounds.X>149,"party sticker moves");
        var sticker=d.GetObject(1)!;
        var spun=sticker.Drag(8,new(sticker.Center.X,0),new(230,sticker.Center.Y),d.Image.Size);
        Check(Math.Abs(spun.Art!.Angle-90)<.01,"rotation uses sticker center");
        var scaled=sticker.Drag(4,sticker.Center,new(240,140),d.Image.Size);
        Check(d.GetObject(1,scaled)!.Bounds.Width==d.GetObject(1,scaled)!.Bounds.Height,"sticker corner locks aspect ratio");
        editor.BeginGesture(sticker.Center,2);editor.PickVariant(3);
        Check(d.GetObject(1)?.Mark.Art?.Variant==3 && d.Recipe.Length==2,"double click changes sticker in place");
        editor.Stampede();
        Check(d.Recipe.Length==10 && Enumerable.Range(2,8).All(i=>d.GetObject(i)?.Bounds.Size==new Size(32,32)),"eight separate native size cats");
        editor.Move(false);Check(d.Recipe.Length==2,"one undo for cat rush");
        editor.Move(true);editor.ToggleParty(false);
        Check(d.Recipe.Length==10 && !editor.PartyMode,"party survives mode switch");
        editor.ChooseParty(PartyKind.Warp);
        editor.BeginGesture(new(96,60));editor.DragGesture(new(138,64));editor.EndGesture(new(150,64));
        Check(d.Recipe.Length==11,"localized warp preview and commit");
        editor.ChooseParty(PartyKind.Brush);
        editor.BeginGesture(new(3,5));editor.DragGesture(new(60,35));editor.CancelGesture();
        Check(d.Recipe.Length==11,"cancel sprinkle brush");
        var overCat=d.GetObject(2)!.Center;
        editor.ChooseParty(PartyKind.Drama);editor.BeginGesture(overCat);editor.EndGesture(new(180,120));
        Check(d.Recipe.Length==12 && d.GetObject(2)!.Center==overCat,"drag effect across a sticker");
        editor.ChooseParty(PartyKind.Drink);editor.BeginGesture(new(20,20));
        editor.RandomParty();
        using var final=d.Replay(d.Recipe);
        Check(d.Recipe.Length>=14 && Same(final,d.Image),"party effects stack and replay "+d.Recipe.Length);
        editor.SetCups(5);editor.SetCups(3);
        Check(d.Recipe.OfType<Mark>().Count(m=>m.Art?.Kind==PartyKind.Drink)==1,"one adjustable drink");
        int total=d.Recipe.Length;
        editor.ResetParty(true);
        Check(d.Recipe.Length==total-1 && !d.Recipe.OfType<Mark>().Any(m=>m.Art?.Kind==PartyKind.Drink),"sober keeps stickers");
        editor.ResetParty(false);
        Check(!d.HasEdits && Same(paper,d.Image),"clear party only");
        editor.ChooseParty(PartyKind.Brush);editor.PickVariant(5);
        for(int i=0;i<5;i++){
            Point at=new(24+i*48,72);
            editor.BeginGesture(at);editor.EndGesture(at);
        }
        Check(d.Recipe.OfType<Mark>().Select(m=>m.Art!.Seed%5).Distinct().Count()==5 &&
            !Same(paper,d.Image),"five money clicks cycle through the five bills");
        using(var bills=(Bitmap)d.Image.Clone()){
            editor.Move(false);editor.Move(true);
            using var replay=d.Replay(d.Recipe);
            Check(Same(bills,d.Image) && Same(bills,replay),"money placement survives undo, redo and frame replay");
        }
        editor.ResetParty(false);
        d.Add(new Mark(Tool.Mask,[new(10,10),new(100,70)],Color.Black,5));
        editor.AddSurprise(7);
        d.Crop(new(5,5,210,125));
        d.Add(new Mark(Tool.Text,[new(20,74)],Color.Navy,5,"Hello"));
        using var mixed=(Bitmap)d.Image.Clone();
        editor.ResetParty(false);
        Check(d.Recipe.Length==3 && d.Image.Width==210 && d.Image.GetPixel(12,12).ToArgb()==Color.Black.ToArgb() &&
            d.GetLabel(2)!=null,"clear retains mask, crop and text in order");
        editor.Move(false);
        Check(Same(mixed,d.Image),"reset undo exact");
        editor.Move(true);
        for(int i=0;i<10;i++){
            editor.AddSurprise(i);editor.Move(false);
            Check(d.Recipe.Length==3,"one undo for surprise "+i);
        }
        editor.Discard();
        foreach(var size in new[]{new Size(600,400),new Size(200,200),new Size(96,48),new Size(20,240)}){
            var sample=new Editor(new Bitmap(size.Width,size.Height),new Preferences());
            try{
                var inner=new Rectangle(size.Width/5,size.Height/5,size.Width-2*(size.Width/5),size.Height-2*(size.Height/5));
                for(int i=0;i<10;i++){
                    sample.AddSurprise(i);
                    var scene=sample.Document;
                    bool safe=scene.Recipe.Length>0;
                    for(int j=0;j<scene.Recipe.Length;j++){
                        var obj=scene.GetObject(j);
                        safe &= obj!=null && obj.Bounds.Width<=64 && obj.Bounds.Height<=64 && !inner.IntersectsWith(obj.Bounds);
                    }
                    for(int y=inner.Top;safe && y<inner.Bottom;y++)
                        for(int x=inner.Left;x<inner.Right;x++)
                            if(scene.Image.GetPixel(x,y).A!=0){safe=false;break;}
                    Check(safe,"surprise leaves center untouched "+size+" roll "+i);
                    sample.Move(false);
                }
            }finally{sample.Discard();}
        }
        if(!desktop)return;
        var large=new Editor(new Bitmap(3840,2160),new Preferences());
        try{
            large.ChooseParty(PartyKind.Eyes);
            var panel=(System.Windows.FrameworkElement)large.Content;
            panel.Measure(new(1024,700));panel.Arrange(new(0,0,1024,700));panel.UpdateLayout();
            large.AddSurprise(9);
            var rev=large.Document.Revision;
            var clock=System.Diagnostics.Stopwatch.StartNew();
            Check(large.StartAim(),"4K group gaze started");
            var sprites=((System.Windows.Controls.Grid)((System.Windows.Controls.ScrollViewer)
                ((System.Windows.Controls.DockPanel)panel).Children.OfType<System.Windows.Controls.ScrollViewer>().Single()).Content)
                .Children.OfType<System.Windows.Controls.Canvas>().Single().Children.OfType<System.Windows.Controls.Image>().Count();
            for(int i=0;i<6;i++){
                System.Threading.Thread.Sleep(17);
                large.Aim(new(i%2*3800,i*200),false);
            }
            Check(sprites==8 && large.Document.Revision==rev,"4K gaze uses seven sprites without changing history");
            Console.WriteLine("4K gaze setup and six inputs including 102 ms pacing: "+clock.ElapsedMilliseconds+" ms");
            large.Aim(new(125,120),true);
            large.Move(false);
            Check(large.Document.Revision==rev,"4K group gaze single undo");
        }finally{large.Discard();}
    }
}
