using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Point=System.Drawing.Point;
using Mark=PixelGrab.EditorDocument.Mark;
using Label=PixelGrab.EditorDocument.Label;
using Edit=PixelGrab.EditorDocument.Edit;

namespace PixelGrab;

internal sealed partial class Editor
{
    bool aiming,copyDrag;
    // Only peel off a trailing run of eyes. A later mask or transform must always render in order.
    readonly Dictionary<int,Image> liveEyes=[];
    void EndAim()
    {
        aiming=false;
        foreach(var sprite in liveEyes.Values)overlay.Children.Remove(sprite);
        liveEyes.Clear();
    }
    void PrepareEyes()
    {
        int first=aimId>=0?aimId:Array.FindIndex(doc.Recipe,e=>e is Mark{Art.Kind:PartyKind.Eyes});
        if(first<0 || doc.Recipe.Skip(first).Any(e=>e is not Mark{Art.Kind:PartyKind.Eyes}))return;
        using var background=doc.Replay(doc.Recipe.Take(first).ToArray());
        image.Source=Images.Source(background);
        for(int i=first;i<doc.Recipe.Length;i++){
            var sprite=new Image{Stretch=Stretch.Fill,IsHitTestVisible=false};
            liveEyes.Add(i,sprite);overlay.Children.Add(sprite);
        }
    }
    void DrawLiveEye(int id,Mark mark)
    {
        var r=doc.GetObject(id)!.Bounds;
        var sprite=liveEyes[id];
        var art=mark.Art!;
        var side=Compat.Clamp((int)Math.Ceiling(Math.Max(r.Width,r.Height)*scale),24,192);
        if(sprite.Tag is not PartyArt prior || prior!=art){
            sprite.Tag=art;sprite.Source=Tile(art with {Angle=0},side);
            sprite.RenderTransformOrigin=new(.5,.5);sprite.RenderTransform=new RotateTransform(art.Angle);
        }
        sprite.Width=r.Width*scale;sprite.Height=r.Height*scale;
        Canvas.SetLeft(sprite,r.X*scale);Canvas.SetTop(sprite,r.Y*scale);
    }
    int aimId=-1;
    long lastAim;
    readonly TextBlock spinHandle=new(){Text="↻",FontSize=17,Width=23,Height=23,
        TextAlignment=TextAlignment.Center,FontWeight=FontWeights.Bold,IsHitTestVisible=false,Visibility=Visibility.Collapsed};
    readonly StackPanel quickActions=new(){Orientation=Orientation.Horizontal,Visibility=Visibility.Collapsed};
    void InitStickerActions()
    {
        overlay.Children.Insert(0,ghost);
        options.SizeChanged+=(_,_)=>partyFit?.Invoke();
        image.MouseLeave+=(_,_)=>HideGhost();
        image.MouseRightButtonDown+=(_,e)=>{
            if(!partyMode||points.Count>0)return;
            if(aiming||eyeAnchor!=null){CancelAim();ClearEyes();e.Handled=true;return;}
            var item=doc.Pick(Coord(e),0);
            if(item?.Mark.Art?.Sticker!=true)return;
            Select(null);SelectObject(item.Id);
            var menu=new ContextMenu();
            void Add(string name,Action act){var entry=new MenuItem{Header=L.T(name)};entry.Click+=(_,_)=>act();menu.Items.Add(entry);}
            Add("更換造型",()=>EditSticker(item));
            if(item.Mark.Art.Kind==PartyKind.Eyes)Add("調整視線",()=>StartAim(item.Id));
            Add("左右翻轉",FlipSticker);Add("建立副本",DuplicateSelected);Add("刪除",DeleteSelected);
            menu.PlacementTarget=image;menu.IsOpen=true;e.Handled=true;
        };
        spinHandle.SetResourceReference(TextBlock.BackgroundProperty,"Primary");
        spinHandle.SetResourceReference(TextBlock.ForegroundProperty,"OnPrimary");
        overlay.Children.Add(spinHandle);
        quickActions.Children.Add(Small("✎",L.T("更換造型"),()=>{if(doc.GetObject(selected) is {} m)EditSticker(m);}));
        quickActions.Children.Add(Small("↔",L.T("左右翻轉"),FlipSticker));
        quickActions.Children.Add(Small("⧉",L.T("建立副本"),DuplicateSelected));
        quickActions.Children.Add(Small("×",L.T("刪除"),DeleteSelected));
        overlay.Children.Add(quickActions);
        PreviewKeyUp+=(_,e)=>{if(aiming && aimId<0 && e.Key is Key.LeftShift or Key.RightShift)CancelAim();};
        Deactivated+=(_,_)=>{CancelAim();HideGhost();};
        partySign!.LostKeyboardFocus+=(_,_)=>{if(editSticker>=0)ApplyStickerStyle();};
    }
    void ShowStickerActions(Label? item)
    {
        if(festival==null)return;
        bool active=partyMode && pointer && !aiming && item?.Mark.Art?.Sticker==true && !Typing;
        spinHandle.Visibility=quickActions.Visibility=When(active);
        if(!active||item==null)return;
        var r=item.Bounds;
        double top=r.Top*scale,bottom=r.Bottom*scale,cx=item.Center.X*scale;
        double spinY=top>=30?top-28:bottom+5;
        Canvas.SetTop(spinHandle,spinY);Canvas.SetLeft(spinHandle,cx-11);
        spinHandle.Visibility=When(spinY+23<=canvas.Height);
        quickActions.Measure(new Size(double.PositiveInfinity,40));
        double width=quickActions.DesiredSize.Width;
        double y=top<30?bottom+32:bottom+7;
        if(y+37>canvas.Height)y=top-68;
        quickActions.Visibility=When(points.Count==0 && width<=canvas.Width && y>=0 && y+37<=canvas.Height);
        Canvas.SetLeft(quickActions,Compat.Clamp(cx-width/2,0,canvas.Width-width));
        Canvas.SetTop(quickActions,y);
    }
    bool SpinAt(Point p)=>spinHandle.Visibility==Visibility.Visible &&
        Math.Abs(p.X*scale-Canvas.GetLeft(spinHandle)-11)<12 && Math.Abs(p.Y*scale-Canvas.GetTop(spinHandle)-11)<12;
    void FlipSticker()
    {
        if(doc.GetObject(selected)?.Mark is {Art:{Sticker:true} art} mark){
            doc.ChangeLabel(selected,mark with {Art=art with {Flip=!art.Flip}});UpdateImage();
        }
    }
    void EditSticker(Label item)
    {
        var art=item.Mark.Art!;
        partyKind=art.Kind;PartyVariant=art.Variant;
        Select(Tool.Party);editSticker=item.Id;
        partySign!.Text=art.Sign;BuildChoices();
        ShowSelection(item);status.Text=L.T("選造型或改字，按勾號完成");
    }
    void ApplyStickerStyle()
    {
        if(doc.GetObject(editSticker)?.Mark is not {Art:{} art} m || art.Kind!=partyKind)return;
        var changed=art with {Variant=PartyVariant,Sign=partySign!.Text};
        if(art==changed)return;
        doc.ChangeLabel(editSticker,m with {Art=changed});UpdateImage();ShowSelection(doc.GetObject(editSticker));
    }
    void FinishSticker()
    {
        int id=editSticker;ApplyStickerStyle();Select(null);SelectObject(id);image.Focus();
    }
    internal bool StartAim(int id=-1)
    {
        if(!partyMode||Typing||points.Count!=0||eyeAnchor!=null||!doc.Recipe.OfType<Mark>().Any(m=>m.Art?.Kind==PartyKind.Eyes))return false;
        if(aiming)return true;
        HideGhost();aiming=true;aimId=id;lastAim=0;
        PrepareEyes();
        foreach(int i in liveEyes.Keys)DrawLiveEye(i,(Mark)doc.Recipe[i]);
        ShowSelection(null);status.Text=L.T("移動滑鼠，再點一下固定視線");return true;
    }
    internal void Aim(Point p,bool commit)
    {
        if(!aiming)return;
        long now=Compat.Milliseconds;
        if(!commit && now-lastAim<(liveEyes.Count>0?16:Math.Max(35,bitmap.Width*(long)bitmap.Height/80000)))return;
        lastAim=now;
        Edit[] next=(Edit[])doc.Recipe.Clone();
        for(int i=0;i<next.Length;i++){
            if(aimId>=0 && i!=aimId || next[i] is not Mark{Art:{Kind:PartyKind.Eyes} art} mark)continue;
            var eye=doc.GetObject(i)!;
            Point local=eye.Map(p,true),center=eye.Map(eye.Center,true);
            double radius=Math.Max(1,Math.Abs(mark.Path[1].X-mark.Path[0].X)*.45);
            next[i]=mark with {Art=art.Facing(local.X-center.X,local.Y-center.Y,radius)};
            if(!commit && liveEyes.Count>0)DrawLiveEye(i,(Mark)next[i]);
        }
        if(commit){
            EndAim();doc.ApplyParty(next);UpdateImage();
        }else if(liveEyes.Count==0){
            using var preview=doc.Replay(next);
            image.Source=Images.Source(preview);
        }
    }
    void CancelAim(){if(aiming){EndAim();UpdateImage();}}
    bool HandlePartyPress(Point p,int clicks)
    {
        if(!partyMode||Typing)return false;
        HideGhost();
        if(aiming){Aim(p,true);return true;}
        if(editSticker>=0){FinishSticker();return true;}
        if(eyeAnchor!=null)return false;
        if(!pointer && partyKind is PartyKind.Brush or PartyKind.Warp or PartyKind.Drink)return false;
        var item=doc.Pick(p,0);
        if(item?.Mark.Art?.Sticker!=true)return false;
        if(clicks>=2){
            Select(null);SelectObject(item.Id);
            if(item.Mark.Art.Kind==PartyKind.Eyes)StartAim(item.Id);else EditSticker(item);
            return true;
        }
        // An effect rectangle may deliberately start on top of a sticker.
        if(!pointer && partyKind==PartyKind.Drama && item.Mark.Art.Kind!=PartyKind.Drama)return false;
        if(!pointer){pointer=true;SyncParty();StartPicking(p,clicks);ShowOptions();return true;}
        return false;
    }
}
