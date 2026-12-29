using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using static PixelGrab.GifPlayer;

namespace PixelGrab;

internal sealed partial class Shelf
{
    readonly Library library;
    readonly Dictionary<string,(DateTime time,BitmapSource image,int duration)> covers=new(StringComparer.OrdinalIgnoreCase);
    Kind filter;
    int page;
    internal static string[] FiltersNames=>[L.T("全部"),L.T("圖片"),"GIF",L.T("色票"),L.T("文字"),L.T("收藏")];
    int unseen;
    bool browsing;
    internal bool HoldView=>browsing || unseen>0;
    GifPlayer? pausedBefore;
    
    internal void PrepareCapture()
    {
        browsing=false;
        if(!IsVisible || Content is not ShelfPanel panel)return;
        panel.EndPeek();CloseZoom();
        pausedBefore=panel.Latest?.Content is GifPlayer {Playing:false} g?g:null;
        browsing=panel.Multiple || panel.Reading || unseen>0 || page>0 || filter!=Kind.All || panel.Selected>0 ||
            panel.Latest?.Content is GifPlayer || Keyboard.FocusedElement is TextBox ||
            current.FirstOrDefault()?.Kind==Kind.Text;
    }
    internal void OpenFromTip()
    {
        ShowRecent();
        FocusFromTip();
    }
    internal void OpenFromTip(Kind kind,string path)
    {
        bool Match(Entry e)=>e.Kind==kind && string.Equals(e.Value,path,StringComparison.OrdinalIgnoreCase);
        // A newer edit can hide the original in the combined view.
        foreach(var category in new[]{Kind.All,kind,Kind.Stars})
        {
            var entries=library.List(category);
            int index=Array.FindIndex(entries,Match);
            if(index<0)continue;
            browsing=false;filter=category;page=index/10;
            RefreshList(L.T("已選取通知中的圖片"),entries:entries);
            Panel.SelectPhoto(index%10);
            Reveal();FocusFromTip();return;
        }
        UI.Error(L.T("這張圖已從歷史移除。"));
    }
    void FocusFromTip()
    {
        UIElement target=this;
        if(Latest?.Content is DockPanel {Tag:TextBox text})target=text;
        else if(Latest!=null)target=Latest;
        UI.OpenForInput(this,target);
    }
    internal void ShowRecent()
    {
        browsing=false;filter=Kind.All;page=0;RefreshList(L.T("最新擷取"));Reveal();
    }
    internal bool Present(string note,string? file,bool show,bool force=false)
    {
        if(HoldView && Content is ShelfPanel view && (!force || view.Multiple) &&
            (current[view.Selected].Kind!=Kind.Photo || File.Exists(current[view.Selected].Value)) &&
            view.Picks.All(i=>File.Exists(current[i].Value)))
        {
            view.Pending(++unseen,ShowRecent);browsing=false;
            if(show)Reveal();
            return false;
        }
        browsing=false;
        filter=Kind.All;page=0;
        if(show){RefreshList(note,file);Reveal();}
        else DeferRefresh(note,file);
        return true;
    }
    internal void EndCapture()
    {
        browsing=false;
        if(pausedBefore!=null && pausedBefore==Latest?.Content)pausedBefore.Pause();
        pausedBefore=null;
    }
    internal Entry AddGif(string path,MouseSample[]? mouse)=>library.Add(Kind.Gif,path,prefs.SaveOcr,mouse);
    internal void EditGif(Entry entry)=>OpenGif(entry,true);
    internal void SaveColor(Entry entry){library.Favorite(entry,prefs.SaveOcr);DeferRefresh(L.T("已加入收藏"));}
    internal void Receive(Kind kind,string data,string note,MouseSample[]? mouse=null,string? snip=null)
    {
        library.Add(kind,data,prefs.SaveOcr,mouse,snip);
        filter=Kind.All; page=0;
        RefreshList(note,kind==Kind.Gif?data:null); Reveal();
    }
    internal Entry AddColors(IEnumerable<int> colors)
    {
        var list=colors.Select(D.Color.FromArgb).ToArray();
        if(list.Length==0)throw new ArgumentException(L.T("尚未選取顏色"));
        var palette=list.AsEnumerable().Reverse().Select(Swatches.Hex).Distinct().Take(30).ToArray();
        return library.Add(Kind.Color,palette[0],prefs.SaveOcr,palette:palette.Length>1?palette:null);
    }
    internal void Colors(IEnumerable<int> colors)
    {
        var item=AddColors(colors);
        var color=D.ColorTranslator.FromHtml(item.Value);
        filter=Kind.All;page=0;
        RefreshList(L.T("已取色")); Reveal();
        Clipboard.SetText(Swatches.Format(color,prefs.ColorFormat));
        Panel.SetNote(L.F("已複製 {0}", Swatches.Hex(color)));
    }
    internal Entry AddText(string text,D.Bitmap image)
    {
        if(string.IsNullOrWhiteSpace(text)) throw new InvalidOperationException(L.T("沒有辨識到文字，請擴大範圍或確認語言套件。"));
        using var ms=new MemoryStream();
        double k=Math.Min(1,Math.Min(1200.0/image.Width,900.0/image.Height));
        using var thumb=new D.Bitmap(image,Math.Max(1,(int)(image.Width*k)),Math.Max(1,(int)(image.Height*k)));
        thumb.Save(ms,D.Imaging.ImageFormat.Png);
        return library.Add(Kind.Text,text,prefs.SaveOcr,snip:Convert.ToBase64String(ms.ToArray()));
    }
    internal void TextResult(string text,D.Bitmap image)
    {
        AddText(text,image);ShowRecent();
        Clipboard.SetText(text); Panel.SetNote(L.T("已複製辨識結果"));
    }
    void Item(ContextMenu menu,string title,Action fn)
    {
        var item=new MenuItem {Header=title};
        item.Click+=(_,_)=> { try { fn(); } catch(Exception ex){UI.Error(ex.Message);} };menu.Items.Add(item);
    }
    void Filters(int total)
    {
        var menu=new ContextMenu();
        foreach(Kind kind in Compat.Values<Kind>())
            Item(menu,(filter==kind?"✓  ":"     ")+FiltersNames[(int)kind]+"   "+library.List(kind).Length,
                ()=>{ filter=kind; page=0; RefreshList(FiltersNames[(int)kind]); });
        if(page>0)Item(menu,L.T("上一頁"),()=>{page--;RefreshList(L.T("上一頁"));});
        if((page+1)*10<total)Item(menu,L.T("下一頁"),()=>{page++;RefreshList(L.T("下一頁"));});
        if(library.List(Kind.Stars).Any(i=>i.Kind==Kind.Color))
            Item(menu,L.T("複製收藏色票 CSS"),()=>
            {
                var colors=library.List(Kind.Stars).Where(i=>i.Kind==Kind.Color).SelectMany(i=>i.Palette??[i.Value]).Distinct();
                Clipboard.SetText(":root {\n"+string.Join("\n",colors.Select((c,i)=>$"  --color-{i+1}: {c};"))+"\n}");
                Panel.SetNote(L.T("已複製 CSS"));
            });
        menu.IsOpen=true;
    }
    internal void PickGif()
    {
        var dialog=new OpenFileDialog {Filter=L.T("GIF 動圖|*.gif")};
        if(dialog.ShowDialog()==true)ImportGif(dialog.FileName);
    }
    internal void ImportGif(string path)
    {
        using(var check=new GifSource(path)) using(check.Frame(0)) {}
        Receive(Kind.Gif,path,L.T("已開啟動圖"));
        OpenGif(library.List(Kind.Gif).First());
    }
    void OpenGif(Entry entry,bool fromTip=false)
    {
        if(Latest?.Content is GifPlayer playing) playing.Pause();
        var editor=new GifEditor(entry,prefs,store,path=>Receive(Kind.Gif,path,L.T("已匯出 GIF")));
        if(fromTip)editor.ShowForInput();else editor.Show();
    }
    void CopyEntry(Entry entry)
    {
        switch(entry.Kind)
        {
            case Kind.Photo: CopyFile(entry.Value);break;
            case Kind.Gif:
                if(!File.Exists(entry.Value))throw new FileNotFoundException(L.T("找不到 GIF，檔案可能已移動。"));
                Clipboard.SetFileDropList(new System.Collections.Specialized.StringCollection {entry.Value});break;
            case Kind.Text: Clipboard.SetText(entry.Value);break;
            case Kind.Color: Clipboard.SetText(Swatches.Format(D.ColorTranslator.FromHtml(entry.Value),prefs.ColorFormat));break;
        }
    }
    void EditEntry(Entry entry)
    {
        switch(entry.Kind)
        {
            case Kind.Photo: EditFile(entry.Value);break;
            case Kind.Gif: if(File.Exists(entry.Value))OpenGif(entry);else Locate(entry);break;
            case Kind.Color:
                using(var picker=new F.ColorDialog {Color=D.ColorTranslator.FromHtml(entry.Value),FullOpen=true})
                    if(picker.ShowDialog()==F.DialogResult.OK) Colors([picker.Color.ToArgb()]);
                break;
            case Kind.Text:
                var menu=new ContextMenu();
                string[] names=[L.T("壓縮多餘空格"),L.T("合併斷行"),L.T("移除空白行"),L.T("全形轉半形"),L.T("還原辨識結果")];
                for(int i=0;i<names.Length;i++)
                {
                    int choice=i;
                    Item(menu,names[i],()=>
                    {
                        entry.Value=choice==4 ? entry.Original??entry.Value:Swatches.Clean(entry.Value,choice);
                        library.Save(prefs.SaveOcr);
                        int selected=Panel.Selected;
                        RefreshList(L.T("已整理文字")); Panel.SelectPhoto(selected);
                    });
                }
                menu.IsOpen=true;break;
        }
    }
    void Favorite(Entry e)
    {
        if(e.Kind==Kind.Text && !e.Star && !prefs.SaveOcr &&
           MessageBox.Show(L.T("收藏會將文字和來源預覽保存在本機，是否繼續？"),L.T("收藏文字"),MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
        library.Favorite(e,prefs.SaveOcr);
        RefreshList(e.Star?L.T("已取消收藏"):L.T("已加入收藏"));
    }
    void SaveEntry(Entry entry)
    {
        if(entry.Kind==Kind.Photo) {SaveFile(entry.Value);return;}
        if(entry.Kind==Kind.Color) {Favorite(entry);return;}
        bool gif=entry.Kind==Kind.Gif;
        var save=new SaveFileDialog { Filter=gif?L.T("GIF 動圖|*.gif"):L.T("文字檔|*.txt"),FileName=gif?Path.GetFileName(entry.Value):L.T("PixelGrab-文字.txt") };
        if(save.ShowDialog()!=true)return;
        if(gif) File.Copy(entry.Value,save.FileName,true);
        else File.WriteAllText(save.FileName,entry.Value,System.Text.Encoding.UTF8);
        Panel.SetNote(L.T("已另存檔案"),save.FileName);
    }
    void ConfigureEntry(Button key,Entry entry,bool large)
    {
        var menu=new ContextMenu();
        key.ContextMenu=menu;
        if(entry.Kind==Kind.Photo)
        {
            ConfigureThumbnail(key,entry.Value,large); menu=key.ContextMenu;
            if(entry.Versions>1)Item(menu,L.F("展開 {0} 個版本（圖片分類）", entry.Versions),()=>{filter=Kind.Photo;page=0;RefreshList(L.T("圖片 · 已展開版本"));});
            if(large && key.Content is Image {Source:BitmapSource bmp})
            {
                if(bmp.PixelHeight>bmp.PixelWidth*2) key.Content=LongView(entry.Value,bmp);
                Item(menu,L.T("放大檢視"),()=>LargePhoto(entry.Value));
                key.ToolTip+=$"　PNG · {new FileInfo(entry.Value).Length/1024.0:0} KB";
            }
        }
        else
        {
            key.ToolTip=entry.Group??(entry.Kind==Kind.Gif?Path.GetFileName(entry.Value)+L.T("  ·  拖出分享，雙擊編輯"):entry.Label+L.T("  ·  單擊選取"));
            Item(menu,L.T("複製")+entry.Label,()=>CopyEntry(entry));
            Item(menu,entry.Kind==Kind.Text?L.T("整理文字"):entry.Kind==Kind.Gif?L.T("編輯動圖"):L.T("調整顏色"),()=>EditEntry(entry));
            if(entry.Kind!=Kind.Color)Item(menu,L.T("另存新檔"),()=>SaveEntry(entry));
            if(entry.Kind==Kind.Gif)
            {
                if(!File.Exists(entry.Value))Item(menu,L.T("重新指定 GIF…"),()=>Locate(entry));
                if(large) Item(menu,L.T("複製目前畫格"),()=> (key.Content as GifPlayer)?.CopyFrame());
                else Item(menu,L.T("複製第一格"),()=>{using var movie=new GifSource(entry.Value);using var frame=movie.Frame(0);Desktop.Copy(frame);});
                if(!large) WireDrag(key,entry.Value);
            }
            Item(menu,entry.Star?L.T("取消收藏"):L.T("從歷史移除"),()=>
            {
                if(entry.Star)Favorite(entry);else RemoveEntry(entry);
            });
            try
            {
                if(!large)
                {
                    if(entry.Kind==Kind.Gif)
                    {
                        var modified=File.GetLastWriteTimeUtc(entry.Value);
                        if(!covers.TryGetValue(entry.Value,out var cover) || cover.time!=modified)
                        {
                            using var src=new GifSource(entry.Value);
                            using var frame=src.Frame(0);
                            double k=Math.Min(235.0/frame.Width,155.0/frame.Height);
                            using var thumb=new D.Bitmap(frame,Math.Max(1,(int)(frame.Width*k)),Math.Max(1,(int)(frame.Height*k)));
                            if(covers.Count>=10) covers.Remove(covers.Keys.First());
                            covers[entry.Value]=cover=(modified,Images.Source(thumb),src.Duration);
                        }
                        key.Content=new Image { Source=cover.image,Stretch=Stretch.UniformToFill };
                        key.ToolTip+=$"   {Stamp(cover.duration)}";
                    }
                    else
                    {
                        var bg=entry.Kind==Kind.Color ? UI.Brush(entry.Value):UI.Skin.ButtonFace;
                        string text=entry.Kind==Kind.Color?entry.Value:entry.Value.Substring(0,Math.Min(36,entry.Value.Length));
                        key.Content=new Border { Background=bg,Child=UI.Text(text,11,ShelfSkin.Ratio((SolidColorBrush)bg,Brushes.Black)>4.5?Brushes.Black:Brushes.White,true).Space(4,0,3,0) };
                    }
                }
                else key.Content=entry.Kind switch
                {
                    Kind.Gif=>new GifPlayer(new Movie(entry.Value,entry.Pointer),true),
                    Kind.Text=>TextView(entry),
                    _=>ColorView(entry)
                };
            }
            catch(Exception){key.Content=large && entry.Kind==Kind.Gif && !File.Exists(entry.Value)?UI.Btn(L.T("找不到 GIF，重新指定…"),()=>Locate(entry)):UI.Text(L.T("無法讀取，請確認來源檔案。"),12);}
        }
        if(entry.Kind is Kind.Photo or Kind.Gif)
        {
            bool temp=entry.Kind==Kind.Photo && !entry.Star;
            Item(menu,temp?L.T("開啟暫存圖片"):L.T("開啟檔案"),()=>UI.OpenResult(entry.Value));
            Item(menu,temp?L.T("開啟暫存位置"):L.T("開啟檔案位置"),()=>UI.OpenLocation(entry.Value));
        }
        if(!entry.Star && entry.Kind==Kind.Color)
            Item(menu,L.T("儲存一組色票…"),()=>PaletteGroup(entry));
        if(!entry.Star)Item(menu,L.T("加入收藏"),()=>Favorite(entry));
        else if(entry.Kind==Kind.Photo)Item(menu,L.T("取消收藏"),()=>Favorite(entry));
    }
    void PaletteGroup(Entry selected)
    {
        var window=new Window {Owner=this};
        UI.Surface(window,L.T("PixelGrab   /   收藏一組色票"),410,465);
        var root=new DockPanel {Margin=new Thickness(17)};
        var name=new TextBox {Text=L.T("我的配色"),MaxLength=40};
        UI.Dock(root,name,Dock.Top);
        var list=new StackPanel();
        var fields=new List<(CheckBox box,Entry item)>();
        foreach(var entry in library.List(Kind.Color).SelectMany(e=>(e.Palette??[e.Value]).Select(v=>e with {Value=v,Palette=null})).GroupBy(e=>e.Value).Select(g=>g.First()))
        {
            var row=new StackPanel {Orientation=Orientation.Horizontal};
            row.Children.Add(new Border {Background=UI.Brush(entry.Value),Width=70,Height=20});
            row.Children.Add(UI.Text("   "+entry.Value,14));
            var box=new CheckBox {Content=row,IsChecked=entry.Value==selected.Value,Margin=new Thickness(3)};
            list.Children.Add(box);fields.Add((box,entry));
        }
        UI.Dock(root,UI.Btn(L.T("加入收藏"),()=>
        {
            if(string.IsNullOrWhiteSpace(name.Text)|| !fields.Any(f=>f.box.IsChecked==true))throw new ArgumentException(L.T("請輸入名稱並勾選色票。"));
            foreach(var pair in fields.Where(f=>f.box.IsChecked==true)) library.Favorite(pair.item,prefs.SaveOcr,name.Text.Trim());
            window.Close();Panel.SetNote(L.T("已收藏 ")+name.Text);
        },true),Dock.Bottom);
        root.Children.Add(new ScrollViewer {Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        window.Content=root;window.ShowDialog();
    }
    FrameworkElement ColorView(Entry item)
    {
        var c=D.ColorTranslator.FromHtml(item.Value);
        var root=new DockPanel {Margin=new Thickness(7)};
        var swatch=new Border {Width=92,CornerRadius=new CornerRadius(4), Background=UI.Brush(item.Value),Margin=new Thickness(0,0,10,0)};
        var bg=(SolidColorBrush)swatch.Background;
        var ink=ShelfSkin.Ratio(bg,Brushes.Black)>=4.5?Brushes.Black:Brushes.White;
        swatch.Child=UI.Text($"{item.Value}\nAa  AA\n{ShelfSkin.Ratio(bg,ink):0.0} : 1",14,ink,true).Space(10,0,0,0);
        var left=new DockPanel{Width=102};
        UI.Dock(root,left,Dock.Left);
        var list=new StackPanel();
        var formats=new ComboBox {ItemsSource=Swatches.Names,SelectedIndex=prefs.ColorFormat,ToolTip=L.T("預設複製格式")};
        if(item.Palette is {} palette)
        {
            var row=new WrapPanel();
            foreach(var hex in palette)
            {
                var chip=UI.Btn("",()=>{
                    item.Value=hex;library.Save(prefs.SaveOcr);
                    int index=Panel.Selected;RefreshList(L.T("已選色"));Panel.SelectPhoto(index);TryCopy(item,index);
                },tip:hex);
                chip.Width=chip.Height=24;chip.MinHeight=0;chip.Padding=new Thickness(0);chip.Margin=new Thickness(1);
                chip.Content=new Border {Width=17,Height=17,Background=UI.Brush(hex)};
                row.Children.Add(chip);
            }
            list.Children.Add(row);
        }
        foreach(int f in new[]{0,2,4})
        {
            string code=Swatches.Format(c,f);
            var copy=UI.Btn((f==2?"RGB   ":"")+code,()=>{Clipboard.SetText(code);Panel.SetNote(L.T("已複製 ")+code);},tip:L.T("按一下複製"));
            copy.HorizontalContentAlignment=HorizontalAlignment.Left;copy.FontSize=12;
            copy.MinHeight=23;copy.Padding=new Thickness(5,1,5,1);copy.Margin=new Thickness(0,0,0,2);
            list.Children.Add(copy);
        }
        formats.SelectionChanged+=(_,_)=> { prefs.ColorFormat=formats.SelectedIndex; persist(prefs);Panel.SetNote(L.T("預設複製 ")+Swatches.Names[prefs.ColorFormat]); };
        if(item.Group!=null)list.Children.Add(UI.Text(item.Group,13,UI.Accent,true));
        
        var tones=new System.Windows.Controls.Primitives.UniformGrid {Rows=1,Height=26};
        for(int i=-3;i<=3;i++)
        {
            int Tone(int v)=>i<0?v*(5+i)/5:v+(255-v)*i/5;
            var tone=D.Color.FromArgb(Tone(c.R),Tone(c.G),Tone(c.B));
            var choice=UI.Btn("",()=>Colors([tone.ToArgb()]),tip:Swatches.Hex(tone));
            choice.Background=UI.Brush(Swatches.Hex(tone)); choice.Margin=new Thickness(1);choice.MinHeight=16;
            tones.Children.Add(choice);
        }
        list.Children.Add(tones);
        formats.Margin=new Thickness(0,4,10,0);formats.FontSize=12;
        UI.Dock(left,formats,Dock.Bottom);left.Children.Add(swatch);
        root.Children.Add(new ScrollViewer {Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        return root;
    }
    FrameworkElement TextView(Entry entry)
    {
        var root=new DockPanel();
        var top=new DockPanel();
        var stats=UI.Text("",12,UI.Muted);
        UI.Dock(root,top,Dock.Top);
        var text=new TextBox {Text=entry.Value,Padding=new Thickness(8,5,8,5),AcceptsReturn=true,VerticalContentAlignment=VerticalAlignment.Top,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,FontSize=15};
        root.Tag=text;
        TextBlock.SetLineHeight(text,23);
        void Stats()=>stats.Text=L.F("{0} 字   ·   {1} 行", entry.Value.Length, entry.Value.Count(c=>c=='\n')+1);
        Stats();
        text.TextChanged+=(_,_)=> {entry.Value=text.Text;Stats();};
        text.LostKeyboardFocus+=(_,_)=>{ if(prefs.SaveOcr || entry.Star)library.Save(prefs.SaveOcr); };
        if(entry.Snip!=null)
        {
            var original=new Image {Visibility=Visibility.Collapsed};
            var toggle=Key(L.T("來源預覽"),()=>{});
            toggle.Click+=(_,_)=>
            {
                if(original.Source==null)
                {
                    using var ms=new MemoryStream(Convert.FromBase64String(entry.Snip));
                    using var bmp=new D.Bitmap(ms); original.Source=Images.Source(bmp);
                }
                bool show=text.Visibility==Visibility.Visible;
                text.Visibility=show?Visibility.Collapsed:Visibility.Visible;
                original.Visibility=show?Visibility.Visible:Visibility.Collapsed;toggle.Content=show?L.T("辨識文字"):L.T("來源預覽");
            };
            UI.Dock(top,toggle,Dock.Right);
            top.Children.Add(stats);
            var grid=new Grid();grid.Children.Add(text);grid.Children.Add(original);root.Children.Add(grid);
        }
        else {top.Children.Add(stats);root.Children.Add(text);}
        return root;
    }
    void LargePhoto(string file)
    {
        var w=new Window(); UI.Surface(w,L.T("PixelGrab    /    放大檢視"),830,590);
        using var src=Storage.Open(file);
        var picture=new Image { Source=Images.Source(src),Width=src.Width,Height=src.Height,Stretch=Stretch.Fill };
        var scroll=new ScrollViewer { Content=picture,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
        int width=src.Width,height=src.Height;
        scroll.PreviewMouseWheel+=(_,e)=>
        {
            double ratio=Compat.Clamp(picture.Width/width*(e.Delta>0?1.2:1/1.2),.05,8);
            picture.Width=width*ratio; picture.Height=height*ratio;e.Handled=true;
        };
        w.Content=scroll;w.Show();
    }
    FrameworkElement LongView(string file,BitmapSource preview)
    {
        var root=new DockPanel();
        var nav=new Image { Source=preview,Width=38, Stretch=Stretch.Fill,Cursor=Cursors.Hand,ToolTip=L.T("拖曳快速導覽") };
        UI.Dock(root,nav,Dock.Right);
        var source=new BitmapImage();
        using(var stream=File.OpenRead(file))
        {
            source.BeginInit();source.CacheOption=BitmapCacheOption.OnLoad;source.StreamSource=stream;
            source.DecodePixelWidth=Compat.Clamp(12000*preview.PixelWidth/preview.PixelHeight,1,760);source.EndInit();source.Freeze();
        }
        var photo=new Image {Source=source,Stretch=Stretch.Uniform};
        var scroll=new ScrollViewer {Content=photo,VerticalScrollBarVisibility=ScrollBarVisibility.Visible};
        root.Tag=photo;
        var fit=Key(L.T("完整"),()=>{});
        fit.Click+=(_,_)=>{bool full=scroll.VerticalScrollBarVisibility==ScrollBarVisibility.Visible;scroll.VerticalScrollBarVisibility=full?ScrollBarVisibility.Disabled:ScrollBarVisibility.Visible;fit.Content=full?L.T("適寬"):L.T("完整");};
        UI.Dock(root,fit,Dock.Left);
        void Jump(MouseEventArgs e)=>scroll.ScrollToVerticalOffset(scroll.ScrollableHeight*e.GetPosition(nav).Y/Math.Max(1,nav.ActualHeight));
        nav.MouseLeftButtonDown+=(_,e)=>{nav.CaptureMouse();Jump(e);e.Handled=true;};
        nav.MouseMove+=(_,e)=>{if(nav.IsMouseCaptured)Jump(e);};
        nav.MouseLeftButtonUp+=(_,_)=>nav.ReleaseMouseCapture();
        root.Children.Add(scroll);return root;
    }
}
