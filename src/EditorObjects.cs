using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Point = System.Drawing.Point;
using Mark = PixelGrab.EditorDocument.Mark;
using SelectionItem = PixelGrab.EditorDocument.Label;

namespace PixelGrab;

internal sealed partial class Editor
{
    bool pointer = true;
    int handle = -1;
    readonly List<Border> handles = [];
    readonly StackPanel objectActions = Group("ObjectActions");
    readonly CheckBox filled = new() { Content = L.T("填色") };
    readonly TextBox number = new() { Width = 56, MaxLength = 3, ToolTip = L.T("輸入編號，按 Enter 套用") };
    readonly StackPanel numberPanel = Group("Number");
    readonly Button pointerButton;
    Button editTextButton = null!;
    internal int SelectedId => selected;
    internal EditorDocument Document => doc;

    void ObjectOptions()
    {
        options.Children.Add(filled);
        numberPanel.Children.Add(UI.Text(L.T("編號"), 13).Space(0, 0, 4, 0));
        numberPanel.Children.Add(number);
        numberPanel.Children.Add(UI.Btn(L.T("從 1 開始"),()=>{Select(Tool.Number);number.Text="1";LayoutImage();},tip:L.T("下一個點從 1 重新編號")).Space(5,0,0,0));
        options.Children.Add(numberPanel);
        number.LostKeyboardFocus += (_, _) => ApplyNumber();
        filled.Click += (_, _) => ApplyObjectStyle();
        editTextButton = UI.Btn(L.T("編輯文字"), () =>
        {
            if (doc.GetLabel(selected) is { } item) BeginText(item.Bounds.Location,item);
        });
        objectActions.Children.Add(editTextButton);
        objectActions.Children.Add(UI.Btn(L.T("建立副本"), DuplicateSelected, tip: "Ctrl + D"));
        objectActions.Children.Add(UI.Btn(L.T("刪除"), DeleteSelected, tip: "Delete"));
        options.Children.Add(objectActions);
        for (int i = 0; i < 8; i++)
        {
            var dot = new Border
            {
                Width = 10, Height = 10, CornerRadius = new CornerRadius(1),
                BorderThickness = new Thickness(2), Visibility = Visibility.Collapsed, IsHitTestVisible = false
            };
            dot.SetResourceReference(Border.BackgroundProperty, "Primary");
            dot.SetResourceReference(Border.BorderBrushProperty, "Line");
            handles.Add(dot); overlay.Children.Add(dot);
        }
    }
    void ShowHandles(SelectionItem? item)
    {
        var coords = item?.Handles ?? [];
        for (int i = 0; i < handles.Count; i++)
        {
            handles[i].Visibility = When(i < coords.Length);
            if (i >= coords.Length) continue;
            Canvas.SetLeft(handles[i], coords[i].X * scale - 5);
            Canvas.SetTop(handles[i], coords[i].Y * scale - 5);
        }
    }
    int HandleAt(Point p) => SpinAt(p)?8:doc.GetObject(selected) is { } obj
        ? BoxHandles.Near(obj.Handles, p, (int)Math.Ceiling(9 / scale)) : -1;
    void ShowSelection(SelectionItem? obj)
    {
        ShowGuide(obj?.Mark.Tool is Tool.Arrow or Tool.Line ? null : obj?.Bounds);
        ShowHandles(obj);
        ShowStickerActions(obj);
    }
    void SelectObject(int id)
    {
        var obj = doc.GetObject(id);
        selected = obj?.Id ?? -1;
        if (pointer) tool = obj?.Mark.Tool;
        ShowOptions();
        LayoutImage();
    }
    void MatchObject()
    {
        var mark = doc.GetObject(selected)?.Mark;
        objectActions.Visibility = When(mark != null && !Typing);
        editTextButton.Visibility = When(tool == Tool.Text);
        if(flipCat!=null)flipCat.Visibility=When(mark?.Art?.Sticker==true);
        numberPanel.Visibility = When(tool == Tool.Number);
        filled.Visibility = When(tool is Tool.Box or Tool.Ellipse);
        if (mark == null)
        {
            number.Text = doc.NextNumber.ToString();
            return;
        }
        if (mark.Tool == Tool.Party) return;
        if (mark.Tool == Tool.Text) { LoadStyle(mark.Lettering); return; }
        color = mark.Color; thickness.Value = mark.Width;
        filled.IsChecked = mark.Filled;
        if (mark.Tool == Tool.Blur) feather.Value = mark.Feather;
        if (mark.Tool == Tool.Number) number.Text = mark.Index.ToString();
        UpdateStyle(); ShowWidth();
    }
    void ApplyNumber()
    {
        if (syncing || tool != Tool.Number) return;
        if (!int.TryParse(number.Text, out int n) || n < 1 || n > 999)
            number.Text = (doc.GetObject(selected)?.Mark.Index ?? doc.NextNumber).ToString();
        else ApplyObjectStyle();
    }
    long lastSliderPreview;
    void ApplyObjectStyle()
    {
        RememberTool();
        if (syncing || selected < 0 || Typing || doc.GetObject(selected) is not { } obj || obj.Mark.Tool == Tool.Text) return;
        var mark = obj.Mark;
        var changed = mark with
        {
            Color = color, Width = (int)thickness.Value,
            Filled = mark.Tool is Tool.Box or Tool.Ellipse && filled.IsChecked == true,
            Index = mark.Tool == Tool.Number && int.TryParse(number.Text, out int n) ? n : mark.Index,
            Feather = tool == Tool.Blur ? (int)feather.Value : mark.Feather
        };
        if (sliding)
        {
            long now = Compat.Milliseconds;
            if (lastSliderPreview > 0 && now - lastSliderPreview < 33) return;
            lastSliderPreview = now;
            using var preview = doc.PreviewLabel(selected,changed);
            image.Source = Images.Source(preview);
            return;
        }
        if (changed == mark) return;
        doc.ChangeLabel(selected, changed);
        UpdateImage();
    }
    internal void DeleteSelected()
    {
        if (selected < 0 || Typing) return;
        doc.ChangeLabel(selected, null);
        SelectObject(-1); UpdateImage();
    }
    internal void DuplicateSelected()
    {
        if (selected < 0 || Typing) return;
        SelectObject(doc.Duplicate(selected)); UpdateImage();
    }
    void StartPicking(Point p, int clicks)
    {
        handle = HandleAt(p);
        dragging = clicks >= 2 && doc.GetLabel(selected) is { } previous ? previous
            : handle >= 0 ? doc.GetObject(selected) : doc.Pick(p, (int)Math.Ceiling(4 / scale));
        if (dragging == null) { SelectObject(-1); return; }
        copyDrag=partyMode && dragging.Mark.Art?.Sticker==true && handle<0 && Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        selected = dragging.Id;
        if (clicks >= 2 && dragging.Mark.Tool == Tool.Text)
        {
            SelectObject(selected); BeginText(p, dragging); dragging = null; return;
        }
        ShowSelection(dragging); points.Add(p);
    }
    void EndPicking(Point end)
    {
        if (dragging != null && (moved || PassedThreshold(end)))
        {
            var next = Shifted(end);
            if(copyDrag)selected=doc.Duplicate(selected,next);
            else if (next.Art!=dragging.Mark.Art || !next.Path.SequenceEqual(dragging.Mark.Path)) doc.ChangeLabel(selected, next);
        }
        SelectObject(selected);
        image.Cursor = Cursors.Arrow;
    }
    void Nudge(Key key)
    {
        if (doc.GetObject(selected) is not { } obj) return;
        int step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10 : 1;
        var next = obj.Moved(key switch
        {
            Key.Left => new(-step, 0), Key.Right => new(step, 0),
            Key.Up => new(0, -step), _ => new(0, step)
        }, bitmap.Size);
        if (next != obj.Mark) { doc.ChangeLabel(selected, next); UpdateImage(); }
    }
}
