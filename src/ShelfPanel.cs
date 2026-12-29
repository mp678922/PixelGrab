using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Threading;

namespace PixelGrab;

internal enum ShelfCommand { Appearance, Capture, Modes, Settings, Hide, Layout, Undo, Copy, Edit, Save, Filter, Pin, Part, Vertical, Horizontal, Batch, Compare }

// Both the live window and the settings preview build this same panel. The preview
// supplies only sample images, with no access to the clipboard or capture history.
internal sealed partial class ShelfPanel : Border
{
    internal readonly ShelfSkin Skin;
    internal readonly DockPanel Header = new() { Background = Brushes.Transparent };
    internal readonly DockPanel Gallery = new();
    internal readonly UniformGrid Actions = new();
    internal readonly UniformGrid Tiles = new();
    internal readonly Button Undo;
    internal readonly Button LayoutToggle;
    readonly Grid stage=new();
    internal Button? Pin {get;private set;}
    internal Button? Latest { get; private set; }
    readonly TextBlock status;
    readonly TextBlock tick;
    readonly Action<ShelfCommand, int>? run;
    readonly Action<Button, int, bool> configure;
    readonly DockPanel root = new();
    readonly FrameworkElement counter;
    readonly Entry[]? files;
    string copyTitle=L.T("複製");
    readonly bool compact;
    readonly int count;
    readonly Border footer;

    internal ShelfPanel(Preferences prefs, int count, string note, bool removed, Action<Button, int, bool> configure,
        Action<ShelfCommand, int>? run = null, Entry[]? items=null,Kind filter=Kind.All,int page=0,int total=0)
    {
        files=items;
        this.run = run; this.configure = configure; this.count = count;
        compact = prefs.Compact; Skin = ShelfSkin.Get(prefs.PixelColor);
        SnapsToDevicePixels = true; UseLayoutRounding = true;
        IsHitTestVisible = run != null;
        BorderThickness = new Thickness(2);
        BorderBrush = Skin.Line;
        CornerRadius = new CornerRadius(5);
        Background = Skin.Paper;
        Child = new Border
        {
            BorderThickness = new Thickness(0, 0, 3, 3),
            BorderBrush = ShelfSkin.Mix(Skin.Paper, Skin.Line, .23),
            CornerRadius = new CornerRadius(3),
            Child = root
        };
        AddHeader();

        var foot = new DockPanel { LastChildFill = true };
        footer = new Border
        {
            Background = Skin.Footer,
            Padding = new Thickness(6, 0, 5, 0),
            Margin = new Thickness(12, 7, 10, 7),
            Child = foot,
            BorderThickness = new Thickness(1, 1, 0, 0),
            BorderBrush = ShelfSkin.Mix(Skin.Paper, Skin.Line, .22)
        };
        var layout = EditorIcons.Compact(compact ? L.T("大圖") : L.T("十宮格"), () => Invoke(ShelfCommand.Layout),compact?L.T("切換到大圖預覽"):L.T("切換到十宮格"));
        LayoutToggle = layout;
        PaintButton(layout, Brushes.Transparent, Skin.Text, Brushes.Transparent, 4);
        layout.Padding = new Thickness(4, 1, 3, 1); layout.Margin = new Thickness(3, 0, 0, 0);
        layout.MinHeight = 23;
        UI.Dock(foot, layout, Dock.Right);
        var filterButton=UI.Btn($"{Shelf.FiltersNames[(int)filter]} {page*10+count}/{(items==null?count:total)} ▾",()=>Invoke(ShelfCommand.Filter),tip:L.T("切換分類、收藏和頁面"));
        PaintButton(filterButton,Skin.Footer,Skin.Text,Skin.Line,3,1);
        if(page==0 && total<=10) filterButton.Content=Shelf.FiltersNames[(int)filter]+" ▾";
        filterButton.FontSize=12; filterButton.Padding=new Thickness(5,1,5,1);
        counter=filterButton.Space(2,1,4,1);
        UI.Dock(foot,counter,Dock.Right);
        Undo = Command(L.T("復原移除"), ShelfCommand.Undo);
        PaintButton(Undo, Skin.Primary, Skin.OnPrimary, Skin.Line, 4);
        Undo.Visibility = removed ? Visibility.Visible : Visibility.Collapsed;
        Undo.Padding = new Thickness(6, 1, 6, 1); Undo.FontSize = 12; Undo.MinHeight = 22;
        UI.Dock(foot, Undo, Dock.Right);
        compare=UI.Btn(L.T("比較"),()=>Invoke(ShelfCommand.Compare),tip:L.T("左右拖曳比較兩張圖片"));
        compare.FontSize=12; compare.Padding=new Thickness(5,1,5,1); compare.MinHeight=23;
        compare.Visibility=Visibility.Collapsed;UI.Dock(foot,compare,Dock.Right);
        tick = UI.Text("✓", 15, Skin.Check, true);
        UI.Dock(foot, tick.Space(1, 0, 6, 0), Dock.Left);
        status = UI.Text("", 12, Skin.Text, true);
        status.HorizontalAlignment=HorizontalAlignment.Left;
        status.TextTrimming = TextTrimming.CharacterEllipsis;
        status.TextWrapping = TextWrapping.NoWrap;
        foot.Children.Add(status);
        SetNote(note);
        UI.Dock(root, footer, Dock.Bottom);

        Gallery.Margin = new Thickness(10, 8, 9, 0);
        root.Children.Add(Gallery);
        if (count == 0)
        {
            var start = filter==Kind.All?Command(L.T("開始截圖    ") + prefs.Keys.GetValueOrDefault(Mode.Region, ""), ShelfCommand.Capture)
                :Command(L.T("這裡還沒有內容　·　切換分類"),ShelfCommand.Filter);
            PaintButton(start, Skin.ButtonFace, Skin.Text, Skin.Line, ShelfSkin.Radius, 1);
            start.FontSize = 15; start.FontWeight = FontWeights.SemiBold;
            if(filter==Kind.All)
            {
                var group=new StackPanel {HorizontalAlignment=HorizontalAlignment.Center};
                var art=new Grid {Width=78,Height=62};
                art.Children.Add(Skin.Logo(54));
                var camera=UI.Text("\uE722",18,Skin.OnPrimary,true);
                camera.FontFamily=new FontFamily("Segoe MDL2 Assets");
                art.Children.Add(new Border {Background=Skin.Primary,Padding=new Thickness(5),HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom,Child=camera});
                group.Children.Add(art);
                group.Children.Add(UI.Text(L.T("準備好截圖了！"),17,Skin.Text,true).Space(0,4,0,4));
                group.Children.Add(UI.Text(L.T("開始第一張截圖  ")+prefs.Keys.GetValueOrDefault(Mode.Region,""),13,Skin.Text,true));
                start.Content=group;
            }
            Gallery.Children.Add(start);
        }
        else
        {
            Tiles.Columns = compact ? prefs.Columns : 5;
            Tiles.Rows = 10 / Tiles.Columns;
            if (!compact) UI.Dock(Gallery, Tiles, Dock.Bottom);
            AddActions();
            Populate(0);
            if (compact) Gallery.Children.Add(Tiles);
            else
            {
                Gallery.Children.Add(stage);
                stage.Children.Add(Latest=Thumbnail(0,true));
                AddPreviewTools();
            }
            PaintSelection();
            hover.Tick += (_,_) => { hover.Stop(); if (pending >= 0 && IsVisible) Peek(pending); };
            IsVisibleChanged += (_,_) => {
                if(!IsVisible){EndPeek();StopScan();}
                else StartScan();
            };
            Unloaded += (_,_) => EndPeek();
        }
        if(run!=null && count>0 && (note.Contains(" px")||note.StartsWith(L.T("已收藏"))||note.StartsWith(L.T("已加入收藏"))||note.StartsWith(L.T("已取色"))||note.StartsWith(L.T("已儲存 GIF"))))
            Loaded+=(_,_)=>{
                if(!IsVisible || !SystemParameters.ClientAreaAnimation)return;
                var target=note.Contains(L.T("收藏"))?Header.Children[0]:photos[0];
                if(Header.Children[0] is Button {Content:ContentControl cat} && cat.Template.FindName("Eyes",cat) is FrameworkElement eyes)
                    eyes.BeginAnimation(OpacityProperty,new System.Windows.Media.Animation.DoubleAnimation(0,1,TimeSpan.FromMilliseconds(175)){FillBehavior=System.Windows.Media.Animation.FillBehavior.Stop});
                target.BeginAnimation(OpacityProperty,new System.Windows.Media.Animation.DoubleAnimation(.45,1,TimeSpan.FromMilliseconds(260)){FillBehavior=System.Windows.Media.Animation.FillBehavior.Stop});
            };
        SizeChanged += (_, _) => Fit();
    }

    readonly DispatcherTimer hover = new() { Interval = TimeSpan.FromMilliseconds(150) };
    readonly List<Button> photos = [];
    System.Windows.Shapes.Rectangle? dash;
    int pending = -1;
    Popup? popup;
    object? pinnedPhoto;
    string noteText = "";
    string? noteFile;
    internal int Selected { get; private set; }
    internal int Peeking { get; private set; } = -1;

    int copyVersion;
    internal async void Copied(int index)
    {
        if(Multiple){SetNote(L.T("已複製單張"));return;}
        SetNote(L.T("已複製"));
        int version = ++copyVersion;
        var button = (Button)Actions.Children[0];
        var label = (TextBlock)((StackPanel)button.Content).Children[1];
        label.Text = L.T("已複製");
        var parts=(StackPanel)button.Content;
        parts.Children.RemoveAt(0);parts.Children.Insert(0,EditorIcons.Icon(L.T("完成勾"),button,17));button.Tag=L.T("完成勾");
        button.Background = Skin.Capture; button.Foreground = Skin.OnCapture;
        await Task.Delay(1050);
        if (version != copyVersion) return;
        label.Text = copyTitle;
        parts.Children.RemoveAt(0);parts.Children.Insert(0,EditorIcons.Icon(L.T("複製"),button,17));button.Tag=L.T("複製");
        button.Background = Skin.Primary; button.Foreground = Skin.OnPrimary;
    }

    internal void ReleasePreview()
    {
        StopScan();ExitText();EndPeek();ClearPart();
        if(Latest?.Content is GifPlayer player) player.Dispose();
    }

    void UpdatePin()
    {
        if(TextKey!=null)TextKey.Visibility=!Multiple && Peeking<0 && scan?.Areas.Length>0?Visibility.Visible:Visibility.Collapsed;
        if(Pin!=null)Pin.Visibility=!Multiple && Peeking<0 && files?[Selected] is {Kind:Kind.Photo} entry && !PinWindow.ContainsFile(entry.Value)
            ?Visibility.Visible:Visibility.Collapsed;
    }
    void PaintSelection()
    {
        UpdatePin();
        if(files!=null && files.Length>0)
        {
            string[] names=files[Selected].Kind switch
            {
                Kind.Gif=>[L.T("複製 GIF"),L.T("編輯動圖"),L.T("另存 GIF")],
                Kind.Color=>[L.T("複製色碼"),L.T("調整顏色"),files[Selected].Star?L.T("取消收藏"):L.T("收藏色票")],
                Kind.Text=>[L.T("複製文字"),L.T("整理文字"),L.T("另存文字")],
                _=>[L.T("複製"),L.T("編輯"),L.T("另存")]
            };
            if(Multiple)names=[L.T("直向拼接"),L.T("橫向拼接"),L.T("批次另存")];
            compare.Visibility=Picks.Count==2?Visibility.Visible:Visibility.Collapsed;
            copyTitle=names[0]; copyVersion++;
            for(int i=0;i<3;i++)
            {
                var key=(Button)Actions.Children[i];
                var parts=(StackPanel)key.Content;
                ((TextBlock)parts.Children[1]).Text=names[i];
                key.ToolTip=names[i];
                var icon=i==2 && files[Selected].Kind==Kind.Color ? L.T("收藏"):i==1 ? files[Selected].Kind switch
                {
                    Kind.Gif=>L.T("剪輯"),Kind.Color=>L.T("畫筆"),Kind.Text=>L.T("文字"),_=>L.T("編輯")
                }:i==2?L.T("另存"):L.T("複製");
                if(Multiple)
                {
                    icon=i==0?L.T("直拼"):i==1?L.T("橫拼"):L.T("批次另存");
                    ((TextBlock)parts.Children[1]).FontSize=ActualWidth<405?12:14;
                    ((TextBlock)parts.Children[1]).Margin=new Thickness(4,0,0,0);
                }
                else
                {
                    ((TextBlock)parts.Children[1]).FontSize=14;
                    ((TextBlock)parts.Children[1]).Margin=new Thickness(8,0,0,0);
                }
                if(key.Tag as string!=icon)
                {
                    parts.Children.RemoveAt(0);parts.Children.Insert(0,EditorIcons.Icon(icon,key,17));key.Tag=icon;
                }
                AutomationProperties.SetName(key,names[i]);
                if(i==0){key.Background=Skin.Primary; key.Foreground=Skin.OnPrimary;}
            }
        }
        for (int i=0; i<photos.Count; i++)
        {
            var item = photos[i];
            bool chosen=Multiple?Picks.Contains(i):i==Selected;
            var flag=((Grid)item.Parent).Children.OfType<TextBlock>().Last();
            flag.Text=Multiple?(Picks.IndexOf(i)+1).ToString():"✓";
            flag.Visibility=chosen?Visibility.Visible:Visibility.Collapsed;
            item.BorderBrush = chosen ? Skin.Primary : Skin.Line;
            item.BorderThickness = new Thickness(chosen ? 3 : 1);
            AutomationProperties.SetItemStatus(item, chosen ? L.T("已選取") : "");
        }
    }

    internal void SelectPhoto(int index)
    {
        EndPeek();
        if(index<0 || index>=count || run==null)return;
        if(Multiple){Picks.Clear();PaintSelection();SetNote(L.T("已取消多選"));}
        if(index==Selected)return;
        if (Selected != index && !compact)
        {
            bool focused = Latest!.IsKeyboardFocused;
            ReleasePreview();
            stage.Children.Remove(Latest);
            stage.Children.Insert(0,Latest = Thumbnail(index, true));
            if (focused) Latest.Focus();
        }
        Selected = index;
        if (compact) Latest = photos[index];
        PaintSelection();StartScan();
        SetNote(index == 0 ? L.T("最新一筆") : L.F("第 {0} 筆", index+1));
    }

    internal void Peek(int index)
    {
        EndPeek();
        if (Multiple || Reading || index < 0 || index >= count || run == null || (!compact && index == Selected)) return;
        if (Keyboard.FocusedElement is TextBox || photos[index].Content is not Border tile) return;
        HideTextPreview();Peeking = index;UpdatePin();
        FrameworkElement picture = tile.Background is ImageBrush brush ?
            new Image { Source = brush.ImageSource, Stretch = Stretch.Uniform, IsHitTestVisible = false }
            : new Border { Background=tile.Background, Child=UI.Text(files?[index].Value??"",14,
                tile.Child is TextBlock content?content.Foreground:Skin.Text,true).Space(8,4,8,4) };
        var layer=new Grid {IsHitTestVisible=false};
        layer.Children.Add(picture);
        var tag=UI.Text(L.T("預覽中"),12,Skin.OnPrimary,true);
        layer.Children.Add(new Border {Background=Skin.Primary,Padding=new Thickness(6,2,6,2),Margin=new Thickness(5),HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,Child=tag});
        picture=layer;
        dash=new System.Windows.Shapes.Rectangle {Stroke=Skin.Primary,StrokeThickness=2,StrokeDashArray=new DoubleCollection{3,2},Margin=new Thickness(1),IsHitTestVisible=false};
        ((Grid)photos[index].Parent).Children.Add(dash);
        if (compact)
        {
            popup ??= new Popup { PlacementTarget = this, Placement = PlacementMode.Left, IsHitTestVisible = false };
            popup.Child = new Border { Background = Skin.Paper, BorderBrush=Skin.Line, BorderThickness = new Thickness(2),
                Padding = new Thickness(5), Width = 330, Height = 210, Child = picture };
            popup.IsOpen = true;
        }
        else
        {
            pinnedPhoto = Latest!.Content;
            Latest.Content = picture;
        }
        status.Text = L.F("預覽中 · 第 {0} 張", index+1);
        tick.Visibility = Visibility.Collapsed;
    }

    internal void EndPeek()
    {
        hover.Stop(); pending = -1;
        if (Peeking < 0) return;
        if(dash?.Parent is Grid parent)parent.Children.Remove(dash);dash=null;
        if (popup != null) { popup.IsOpen = false; popup.Child = null; }
        if (!compact) { Latest!.Content = pinnedPhoto; pinnedPhoto = null; }
        Peeking = -1;UpdatePin();
        SetNote(noteText,noteFile); Fit();
    }

    internal void SetNote(string note,string? output=null)
    {
        noteText = note; noteFile=output;
        status.Inlines.Clear();
        var parts = note.Split(new[] { '·' }, 2).Select(part => part.Trim()).ToArray();
        bool hasSize = parts.Length == 2 && parts[0].EndsWith("px", StringComparison.Ordinal);
        string message = hasSize ? parts[1] : note;
        status.Text = message switch
        {
            "已複製、保留" => L.T("已複製"),
            "已複製、保留、存檔" => L.T("已複製並存檔"),
            "已保留、存檔" => L.T("已存檔"),
            "已保留" => L.T("已加入歷史"),
            _=>L.T(message)
        };

        tick.Visibility = (message.StartsWith("已", StringComparison.Ordinal) || L.IsSuccess(status.Text)) ? Visibility.Visible : Visibility.Collapsed;
        if(output!=null)
        {
            UI.OpenLink(status,output);
            if(IsVisible && count>0 && SystemParameters.ClientAreaAnimation && Actions.Children.Count==3)
            {
                var saved=(StackPanel)((Button)Actions.Children[2]).Content;
                var jump=new TranslateTransform();saved.Children[0].RenderTransform=jump;
                jump.BeginAnimation(TranslateTransform.YProperty,new System.Windows.Media.Animation.DoubleAnimation(0,-3,TimeSpan.FromMilliseconds(130))
                    {AutoReverse=true,FillBehavior=System.Windows.Media.Animation.FillBehavior.Stop});
            }
        }
        footer.ToolTip = output==null?note:note+"\n"+output;
    }

    internal void Pending(int count,Action show)
    {
        var bar=(DockPanel)footer.Child;
        if(bar.Children[bar.Children.Count-1] is Button old)bar.Children.Remove(old);
        status.Visibility=tick.Visibility=Visibility.Collapsed;
        var button=UI.Btn(L.F("查看最新 +{0}", count),show,true,L.T("查看最新擷取"));
        button.MinHeight=22;button.FontSize=12;button.Padding=new Thickness(4,0,4,0);
        button.HorizontalAlignment=HorizontalAlignment.Left;
        bar.Children.Add(button);
    }
    internal void HideUndo() { Undo.Visibility = Visibility.Collapsed; Fit(); }

    void Fit()
    {
        counter.Visibility = ActualWidth < 420 && Undo.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        status.MaxWidth = Math.Max(75, ActualWidth - 208 - (Undo.Visibility == Visibility.Visible ? 45 : 0));

        if (count == 0) return;
        if(Multiple)foreach(Button key in Actions.Children)
            ((TextBlock)((StackPanel)key.Content).Children[1]).FontSize=ActualWidth<405?12:14;
        if (!compact) Tiles.Height = Compat.Clamp(ActualHeight * .28, 52, 150);
        Actions.Height = ActualHeight < 265 ? 33 : 40;
        Actions.Margin = new Thickness(0,1,0,2);
    }

    void Invoke(ShelfCommand command, int index = 0) => run?.Invoke(command, index);

    Button Command(string label, ShelfCommand command) => UI.Btn(label, () => Invoke(command));

    void PaintButton(Button button, SolidColorBrush fill, SolidColorBrush text, SolidColorBrush edge,
        double radius, double border = 0, bool raised = false, double bevel = 0)
    {
        button.Template = (ControlTemplate)Application.Current.FindResource("ShelfButton");
        button.Padding = new Thickness(3, 1, 3, 1); button.Margin = new Thickness(0); button.MinHeight = 0;
        button.Focusable = run != null; button.IsTabStop = run != null;
        button.Background = fill; button.Foreground = text; button.BorderBrush = edge;
        button.BorderThickness = new Thickness(border);
        button.HorizontalContentAlignment = HorizontalAlignment.Center; button.VerticalContentAlignment = VerticalAlignment.Center;
        var res = button.Resources;
        res["KeyCorner"] = new CornerRadius(radius);
        res["KeyOffset"] = raised ? new Thickness(0, 0, 2, 2) : new Thickness(0);
        res["KeyShadow"] = raised ? Skin.Line : Brushes.Transparent;
        res["KeyShade"] = ShelfSkin.Mix(fill, Skin.Line, .23);
        res["KeyDepth"] = new Thickness(0, 0, 0, bevel);
        res["KeyFocus"] = Skin.Check;
    }

    void AddHeader()
    {
        var top = new Border
        {
            Child = Header,
            Background = Skin.Header,
            CornerRadius = new CornerRadius(3, 3, 0, 0),
            BorderBrush = Skin.Line,
            BorderThickness = new Thickness(0, 0, 0, 2),
            Padding = new Thickness(11, 5, 7, 5)
        };
        UI.Dock(root, top, Dock.Top);
        var titleColor = Skin.Title;
        var logo = UI.Btn("", () => Invoke(ShelfCommand.Appearance), false, L.T("切換像素小舖配色"));
        PaintButton(logo, Brushes.Transparent, titleColor, Brushes.Transparent, 4);
        var mascot=Skin.Logo(25);
        logo.Content=mascot;logo.Padding=new Thickness(1);
        if(run!=null && SystemParameters.ClientAreaAnimation)
        {
            var nap=new DispatcherTimer {Interval=TimeSpan.FromSeconds(45)};
            void Rest(bool asleep)
            {
                nap.Stop();
                if(mascot.Template.FindName("Eyes",mascot) is FrameworkElement eyes)
                    eyes.RenderTransform=asleep?new ScaleTransform(1,.18,15,16):Transform.Identity;
            }
            nap.Tick+=(_,_)=>Rest(true);
            IsVisibleChanged+=(_,_)=>{if(IsVisible && !IsMouseOver)nap.Start();else if(!IsVisible)nap.Stop();};
            Unloaded+=(_,_)=>nap.Stop();
            MouseEnter+=(_,_)=>Rest(false);
            MouseLeave+=(_,_)=>{if(IsVisible)nap.Start();};
            PreviewKeyDown+=(_,_)=>{Rest(false);if(!IsMouseOver)nap.Start();};
        }
        AutomationProperties.SetName(logo, L.T("外觀與配色"));
        UI.Dock(Header, logo.Space(0, 0, 6, 0), Dock.Left);
        void Icon(string glyph, string title, ShelfCommand command)
        {
            var icon = UI.Symbol(glyph, title, () => Invoke(command));
            PaintButton(icon, Skin.ButtonFace, Skin.Text, Skin.Line, 3, 1, false, 2);
            icon.Width = icon.Height = 26; icon.Padding = new Thickness(1);
            icon.Margin = new Thickness(5, 0, 0, 0);
            UI.Dock(Header, icon, Dock.Right);
        }
        Icon("\uE921", L.T("隱藏至系統匣"), ShelfCommand.Hide);
        Icon("\uE713", L.T("設定"), ShelfCommand.Settings);
        Icon("\uE712", L.T("更多擷取方式"), ShelfCommand.Modes);
        var snap = EditorIcons.Button(L.T("截圖"), () => Invoke(ShelfCommand.Capture));
        PaintButton(snap, Skin.Capture, Skin.OnCapture, Skin.Line, 3, 1, false, 2);
        snap.FontWeight = FontWeights.SemiBold;
        snap.Padding = new Thickness(7, 1, 7, 1);
        snap.Margin = new Thickness(8,0,0,0);
        snap.Height = 27;
        UI.Dock(Header, snap, Dock.Right);
        var brand = UI.Text("PixelGrab", 20, titleColor, true);
        brand.TextWrapping = TextWrapping.NoWrap; brand.TextTrimming = TextTrimming.CharacterEllipsis;
        brand.FontWeight = FontWeights.Bold;
        brand.FontFamily = new FontFamily("Consolas");
        brand.Effect = new System.Windows.Media.Effects.DropShadowEffect
        {
            BlurRadius = 0,
            ShadowDepth = 2,
            Direction = 315,
            Opacity = .7,
            Color = Skin.Title == Brushes.White ? Skin.Line.Color : Colors.White
        };
        Header.SizeChanged+=(_,_)=>brand.FontSize=Header.ActualWidth<370 ? 16 : 20;
        Header.Children.Add(brand);
    }

    void AddActions()
    {
        Actions.Rows = 1; Actions.Columns = 3;
        Actions.Margin = new Thickness(0, 0, 0, 7);
        Actions.Height = 43;
        void Add(string label, ShelfCommand command, bool primary = false)
        {
            var key = EditorIcons.Button(label, () => Invoke(!Multiple?command:command switch {
                ShelfCommand.Copy=>ShelfCommand.Vertical,ShelfCommand.Edit=>ShelfCommand.Horizontal,_=>ShelfCommand.Batch}, Selected));
            PaintButton(key, primary ? Skin.Primary : Skin.ButtonFace, primary ? Skin.OnPrimary : Skin.Text,
                Skin.Line, ShelfSkin.Radius, primary?2:1, primary, primary?3:1);
            key.Margin = new Thickness(3, 1, 3, 1);
            key.FontWeight = FontWeights.SemiBold;
            var content = (StackPanel)key.Content;
            ((TextBlock)content.Children[1]).FontSize = 14;
            ((TextBlock)content.Children[1]).Margin = new Thickness(8, 0, 0, 0);
            key.Tag=command==ShelfCommand.Edit?L.T("編輯"):command==ShelfCommand.Copy?L.T("複製"):L.T("另存");
            Actions.Children.Add(key);
        }
        Add(L.T("複製"), ShelfCommand.Copy, true); Add(L.T("編輯"), ShelfCommand.Edit); Add(L.T("另存"), ShelfCommand.Save);
        UI.Dock(Gallery, Actions, Dock.Bottom);
    }

    Button Thumbnail(int index, bool large)
    {
        var image = UI.Btn("", () => SelectPhoto(index));
        if(files?[index].Kind==Kind.Photo && run!=null)
        {
            if(large)WirePart(image,index);
            else image.PreviewMouseLeftButtonDown+=(_,e)=>{
                if(Keyboard.Modifiers!=ModifierKeys.Control)return;
                e.Handled=true;TogglePick(index);
            };
        }
        image.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount != 2 || large && image.Content is not Border && image.Content is not GifPlayer) return;
            e.Handled = true;
            EndPeek();
            Invoke(ShelfCommand.Edit, index);
        };
        image.PreviewKeyDown += (_,e) =>
        {
            if (e.Key != Key.Enter || e.OriginalSource is TextBox) return;
            e.Handled = true;
            Invoke(ShelfCommand.Edit, index);
        };
        PaintButton(image, Skin.ButtonFace, Skin.Text, index == 0 && compact ? Skin.Check : Skin.Line, 3, 2);
        if(large)
        {
            var dots=new GeometryDrawing(ShelfSkin.Mix(Skin.ButtonFace,Skin.Line,.14),null,new RectangleGeometry(new Rect(0,0,1,1)));
            var paper=new DrawingGroup();
            paper.Children.Add(new GeometryDrawing(Skin.ButtonFace,null,new RectangleGeometry(new Rect(0,0,10,10))));
            paper.Children.Add(dots);
            var texture=new DrawingBrush(paper){TileMode=TileMode.Tile,ViewportUnits=BrushMappingMode.Absolute,Viewport=new Rect(0,0,10,10)};
            texture.Freeze();image.Background=texture;
        }
        image.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        image.VerticalContentAlignment = VerticalAlignment.Stretch;
        image.Margin = new Thickness(3); image.Padding = new Thickness(0);
        image.ClipToBounds = true;
        AutomationProperties.SetName(image, L.F("第 {0} 張截圖，按 Enter 編輯", index + 1));
        if (compact && index == 0) Latest = image;
        configure(image, index, large);
        if (image.Content is Image { Source: not null } source)
        {
            var photo = new Border
            {
                Background = new ImageBrush(source.Source) { Stretch = source.Stretch },
                CornerRadius = new CornerRadius(1)
            };
            RenderOptions.SetBitmapScalingMode(photo, large ? BitmapScalingMode.Linear : BitmapScalingMode.HighQuality);
            image.Content = photo;
        }
        if(!large && files?[index].Kind==Kind.Photo && image.ContextMenu is {} menu)
        {
            var multi=new MenuItem {Header=L.T("多選圖片    Ctrl＋點擊")};
            multi.Click+=(_,_)=>{if(!Multiple)SelectPhoto(index);TogglePick(index);};
            menu.Items.Add(multi);
        }
        return image;
    }

    void Populate(int first)
    {
        for (int i = first; i < 10; i++)
        {
            if (i >= count)
            {
                Tiles.Children.Add(new Border
                {
                    Background = ShelfSkin.Mix(Skin.Paper, Skin.Text, .08),
                    CornerRadius = new CornerRadius(ShelfSkin.Radius * .6),
                    Margin = new Thickness(3)
                });
                continue;
            }
            int index = i;
            var tile = new Grid { ClipToBounds = true };
            var photo = Thumbnail(index, false);
            photos.Add(photo);
            tile.Children.Add(photo);
            if(files!=null && (files[index].Kind!=Kind.Photo || files[index].Versions>1))
            {
                var badge=UI.Text(files[index].Versions>1?L.F("{0} 版", files[index].Versions):files[index].Palette is {} palette?L.F("{0} 色", palette.Length):files[index].Label,10,Skin.OnPrimary,true);
                badge.IsHitTestVisible=false; badge.Background=Skin.Primary;
                badge.HorizontalAlignment=HorizontalAlignment.Right;badge.VerticalAlignment=VerticalAlignment.Bottom;
                badge.Padding=new Thickness(3,0,3,0); badge.Margin=new Thickness(4);
                tile.Children.Add(badge);
            }
            var flag = UI.Text("✓",11,Skin.OnPrimary,true);
            flag.IsHitTestVisible = false; flag.Background = Skin.Primary;
            flag.HorizontalAlignment = HorizontalAlignment.Left; flag.VerticalAlignment = VerticalAlignment.Top;
            flag.Padding = new Thickness(3,0,3,0); flag.Margin = new Thickness(4);
            tile.Children.Add(flag);
            if (run != null)
            {
                var quick = UI.Symbol("\uE8C8", L.T("複製這一筆"), () => Invoke(ShelfCommand.Copy, index));
                PaintButton(quick, Skin.ButtonFace, Skin.Text, Skin.Line, 3, 1);
                quick.Padding = new Thickness(2); quick.FontSize = 12; quick.MinHeight = 18;
                quick.HorizontalAlignment = HorizontalAlignment.Right; quick.VerticalAlignment = VerticalAlignment.Top;
                quick.Visibility = Visibility.Hidden;
                tile.MouseEnter += (_, _) =>
                {
                    quick.Visibility = Visibility.Visible;
                    if (Mouse.LeftButton != MouseButtonState.Released) return;
                    pending = index; hover.Start();
                };
                tile.MouseLeave += (_, _) => { quick.Visibility = Visibility.Hidden; EndPeek(); };
                tile.Children.Add(quick);
            }
            Tiles.Children.Add(tile);
        }
    }
}
