using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Media;
using System.Windows.Controls.Primitives;
using PixelGrab;
using W=System.Windows;
using C=System.Windows.Controls;

internal static partial class Checks
{
    static void CheckLanguages(string root,bool tips)
    {
        Check(L.Resolve("auto","zh-CN")=="zh-TW" && L.Resolve("auto","ja-JP")=="ja" &&
            L.Resolve("auto","de-DE")=="en" && L.Resolve("en","ja-JP")=="en","Windows language and override");
        var folder=Directory.CreateDirectory(Path.Combine(root,"languages")).FullName;
        var store=new Storage(folder);
        using var image=new Bitmap(430,200);
        using(var g=Graphics.FromImage(image)) g.Clear(System.Drawing.Color.SeaGreen);
        store.Add(image);
        var gif=Path.Combine(folder,"demo.gif");
        using(var stream=File.Create(gif))
        {
            var writer=new GifWriter(stream);
            writer.Add(image,0);
            image.SetPixel(1,1,System.Drawing.Color.Black);
            writer.Add(image,100);writer.Finish(200);
        }
        var clip=new Library(store).Add(Kind.Gif,gif,false);
        var photos=new Storage(Path.Combine(folder,"sample-history"));
        using var asset=W.Application.GetResourceStream(new Uri("pack://application:,,,/PixelGrab;component/ShelfSample.png")).Stream;
        using var poster=new Bitmap(asset);
        for(int i=8;i>=0;i--)
        {
            using var tile=poster.Clone(new Rectangle(i*90,365,90,90),poster.PixelFormat);
            photos.Add(tile);
        }
        using var scene=poster.Clone(new Rectangle(0,0,810,365),poster.PixelFormat);
        photos.Add(scene);
        foreach (string lang in new[]{"en","ja","zh-TW"})
        {
            var prefs=new Preferences { Language=lang, Folder=folder };
            store.Write(prefs);
            L.Use(store.Read().Language);
            using(var canvas=new Bitmap(540,220))
            using(var graphics=Graphics.FromImage(canvas))
            {
                bool alt=false;
                using var hint=new Selection(Mode.Region,image,new Rectangle(-15000,-15000,430,200))
                    {ScreenShortcut="PrtSc",Held=key=>alt && key==18};
                var bounds=new Rectangle(Point.Empty,canvas.Size);
                var compact=hint.PaintHint(graphics,bounds);
                alt=true;hint.UpdateHintKeys();
                Check(hint.PaintHint(graphics,bounds)==compact,"Ignore Alt held at capture start "+lang);
                alt=false;hint.UpdateHintKeys();
                alt=true;hint.UpdateHintKeys();hint.UpdateHintKeys();
                alt=false;hint.UpdateHintKeys();
                var expanded=hint.PaintHint(graphics,bounds);
                Check(compact.Width<440 && expanded.Height>compact.Height && bounds.Contains(expanded)
                    && expanded.Width<canvas.Width,$"Compact and expanded capture hints {lang} {compact} {expanded}");
                alt=true;hint.UpdateHintKeys();
                Check(hint.PaintHint(graphics,bounds)==compact,"Second Alt collapses capture hints "+lang);
            }
            Check(L.Language==lang && L.T("截圖")==(lang=="en"?"Capture":lang=="ja"?"撮影":"截圖"),"Language saved "+lang);
            void Render(W.Window w,string name)
            {
                Capture(w,folder,lang+name);
                void Visit(W.DependencyObject o)
                {
                    if(o is W.FrameworkElement e && e.Visibility!=W.Visibility.Visible)return;
                    if(o is C.TextBlock t && t.Text.Length>0 && t.ActualWidth>0 && LayoutInformation.GetLayoutClip(t)!=null)
                        throw new InvalidDataException($"Clipped text in {lang}{name}: {t.Text}");
                    for(int i=0;i<VisualTreeHelper.GetChildrenCount(o);i++)Visit(VisualTreeHelper.GetChild(o,i));
                }
                Visit(w.Content as W.DependencyObject ?? w);
            }
            var welcome = new Welcome(prefs,TestStartup(folder),store.Write);
            Render(welcome,"welcome"); welcome.Close();
            var shelf=new Shelf(store,prefs,_=>{},()=>{},_=>{});
            Render(shelf,"shelf");shelf.Width=shelf.MinWidth;shelf.Height=shelf.MinHeight;Render(shelf,"small");
            shelf.Exiting=true;shelf.Close();
            var preview=new Shelf(photos,prefs.Clone(),_=>{},()=>{},_=>{});
            preview.RefreshList(L.T("已複製截圖"));
            Render(preview,"preview");
            preview.Exiting=true;preview.Close();
            var wizard=new PrintScreenWizard(new PrintScreenControl(folder,new FakeKeyboard(SnippingSetting.SystemDefault)));
            Render(wizard,"wizard");wizard.Close();
            var setup=new RecordingSetup(new RecordingOptions{Last=new(55,30,810,365)},()=>{},true);
            Render(setup,"record");setup.Close();
            var settings=new Settings(prefs,p=>{store.Write(p);return "";},()=>{},TestStartup(folder),()=>{});
            var tabs=((C.DockPanel)settings.Content).Children.OfType<C.TabControl>().Single();
            foreach(var width in new[]{settings.Width,settings.MinWidth})
            {
                settings.Width=width;
                for(int i=0;i<3;i++) { tabs.SelectedIndex=i; Render(settings,"settings"+width+"-"+i); }
            }
            var general=(C.StackPanel)((C.ScrollViewer)((C.TabItem)tabs.Items[0]).Content).Content;
            tabs.SelectedIndex=0;
            var about=general.Children.OfType<C.Expander>().Last();
            about.IsExpanded=true;
            var credit=(C.WrapPanel)((C.StackPanel)about.Content).Children[0];
            Check(credit.Children.OfType<C.TextBlock>().Single().Text=="Hikari Yun" &&
                (string)credit.Children.OfType<C.Button>().Single().ToolTip=="https://github.com/mp678922/PixelGrab","About credit "+lang);
            ((C.ScrollViewer)((C.TabItem)tabs.Items[0]).Content).ScrollToEnd();
            Render(settings,"about");
            var languages=((C.DockPanel)general.Children[0]).Children.OfType<C.ComboBox>().Single();
            Check((string)languages.SelectedItem==(lang=="en"?"English":lang=="ja"?"日本語":"繁體中文"),"Current language name "+lang);
            languages.SelectedIndex=0;
            settings.Save();
            Check(store.Read().Language=="auto","Return to Windows language "+lang);
            var editor=new Editor(new Bitmap(image),prefs);
            Render(editor,"edit");editor.Width=editor.MinWidth;Render(editor,"narrow");
            editor.ChooseParty(PartyKind.Cat);
            editor.Stampede();
            editor.ChooseParty(PartyKind.Cat);
            Render(editor,"party");
            var toolbar=(C.Primitives.UniformGrid)((C.DockPanel)editor.Content).Children.OfType<C.Border>().Single().Child;
            var reset=toolbar.Children.OfType<C.Button>().Last();
            Check(reset.IsEnabled && reset.Content is C.StackPanel actions && actions.Children[0] is C.Canvas broom &&
                broom.Children.OfType<W.Shapes.Path>().Count()>=5 && ((C.TextBlock)actions.Children[1]).Text==L.T("清除特效"),
                "party reset uses dedicated broom icon "+lang);
            editor.ChooseParty(PartyKind.Brush);
            Render(editor,"brush");
            editor.ChooseParty(PartyKind.Eyes);Render(editor,"eyes");
            editor.ChooseParty(PartyKind.Cat);editor.PickVariant(5);Render(editor,"thumb");
            editor.ChooseParty(PartyKind.Drink);editor.SetCups(5);Render(editor,"drinks");
            editor.ChooseParty(PartyKind.Drama);editor.PickVariant(7);Render(editor,"boss");
            editor.ChooseParty(PartyKind.Warp);Render(editor,"warp");
            editor.Discard();
            System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() =>
            {
                var movie=new GifEditor(clip,prefs,store,_=>{});
                Render(movie,"movie");movie.Width=movie.MinWidth;Render(movie,"narrowGif");movie.Close();
            },System.Windows.Threading.DispatcherPriority.Normal);
            if(tips)
            {
                var tip=new CaptureTip(prefs,()=>{});
                tip.Push(new(Kind.Photo,L.T("已複製截圖"),"430 × 200"+L.T("  ·  Ctrl + V 貼上"),null,(L.T("編輯"),()=>{}),(L.T("另存"),()=>{}),Controller.Mini(image)));
                Render(tip,"tip");tip.Close();
            }
        }
    }
}
