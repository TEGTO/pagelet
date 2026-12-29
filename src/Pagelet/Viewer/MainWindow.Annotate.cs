using System.Drawing;
using Pagelet.Annotations;
using Pagelet.Document;
using Pagelet.Native;
using Pagelet.Selection;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;

namespace Pagelet.Viewer;

// Tools, the selected annotation, the editor for annotation texts, and saving.
internal sealed unsafe partial class MainWindow
{
    private const float TextBoxFontSize = 12;
    private const float TextBoxLine = 1.2f;
    private const float TextBoxPadding = 4;
    private const float NewTextBoxWidth = 200;
    private const float SmallestShape = 3;
    private const int EditorWidth = 260;
    private const int EditorHeight = 110;
    private const int BubbleWidth = 300;
    private const int NoticeHeight = 30;

    // Closed once the worker has answered. True after a save, false while an edit is still on its way.
    private readonly Dictionary<DocumentView, bool> _closing = [];
    private bool _closesWindow;
    private Tool? _tool;
    private TextEditing? _editing;

    // The text of an annotation being typed. Area is that of the annotation.
    private sealed record TextEditing(InlineEdit Editor, TextPainter Font, DocumentView View, int Page, RectangleF Area, bool IsTextBox, Action<string> Accept);

    // For tests, like View.
    public AnnotationKind? ActiveTool => _tool?.Kind;

    private bool ShowsAnnotateBar => _view != null && (_tool != null || (_settings.ShowAnnotateBar && !_isFullScreen));

    private Rectangle AnnotateRow => new(0, Bar.Bottom, ClientSize.Width, ShowsAnnotateBar ? AnnotateBar.Height(_dpiScale) : 0);

    private AnnotationKind? StyledKind => _tool?.Kind ?? (_view?.Annotations.Selected is { IsEditable: true } selected ? selected.Kind : null);

    private AnnotateBarState AnnotateState
    {
        get
        {
            var annotations = _view!.Annotations;
            var style = _tool?.Style ?? (annotations.Selected is { } selected ? new ToolStyle(selected.Color, selected.Width) : default);
            return new AnnotateBarState(_tool?.Kind, StyledKind != null, style, annotations.CanUndo, annotations.CanRedo, annotations.CanSave, _hover.OnSelectionBar ? null : _hover.Command);
        }
    }

    // The toolbar beside selected text or the selected annotation, or nothing.
    private IReadOnlyList<BarItem> SelectionItems
    {
        get
        {
            if (_view is not { Viewport.IsEmpty: false } view || _editing != null || _pointer is { IsDragging: true })
            {
                return [];
            }

            IReadOnlyList<BarItem> items = [];
            if (_selectionBar is { } bar)
            {
                items = SelectionBar.TextItems(bar.At, PageArea().Size, _dpiScale, view.Annotations.Obstacle == null);
            }
            else if (view.Annotations is { Obstacle: null, Selected: { IsEditable: true } selected } && view.Viewport.ToScreen(selected.Page, selected.Area) is var box
                && box.IntersectsWith(new Rectangle(Point.Empty, PageArea().Size)))
            {
                items = SelectionBar.AnnotationItems(box, PageArea().Size, _dpiScale);
            }

            var origin = PageArea().Location;
            return [.. items.Select(i => i with { Bounds = i.Bounds with { X = i.Bounds.X + origin.X, Y = i.Bounds.Y + origin.Y } })];
        }
    }

    private Rectangle NoticeStrip
    {
        get
        {
            var area = PageArea();
            return area with { Height = Math.Min(area.Height, (int)(NoticeHeight * _dpiScale)) };
        }
    }

    private IReadOnlyList<BarItem> NoticeItems
    {
        get
        {
            var strip = NoticeStrip;
            return _view?.Notice == null ? [] : [new(ViewCommand.CloseNotice, strip with { X = strip.Right - strip.Height, Width = strip.Height }, "Close")];
        }
    }

    // False when the command has nothing to do with annotations.
    private bool RunAnnotating(ViewCommand command, DocumentView view)
    {
        if (AnnotateBar.KindOf(command) is { } kind)
        {
            UseTool(view, kind);
            return true;
        }

        if (Swatches.ColorOf(command) is { } color)
        {
            SetStyle(view, s => s with { Color = color });
            return true;
        }

        if (Swatches.WidthOf(command) is { } width)
        {
            SetStyle(view, s => s with { Width = width });
            return true;
        }

        var selected = view.Annotations is { Obstacle: null, Selected: { IsEditable: true } annotation } ? annotation : null;
        switch (command)
        {
            case ViewCommand.CustomColor:
                if (StyledKind != null && _actions.PickColor(Handle, AnnotateState.Style.Color) is { } picked)
                {
                    SetStyle(view, s => s with { Color = picked });
                }

                return true;
            case ViewCommand.EditNote when selected != null:
                EditText(view, selected);
                return true;
            case ViewCommand.Delete when selected != null:
                view.Annotations.Delete(selected);
                view.Annotations.Select(null);
                return true;
            case ViewCommand.Undo or ViewCommand.Redo:
                view.Annotations.Undo(redo: command == ViewCommand.Redo);
                return true;
            case ViewCommand.Save:
                view.Save();
                return true;
            case ViewCommand.SaveCopy:
                SaveCopy(view);
                return true;
            case ViewCommand.ToggleBookmark when view.Annotations.Obstacle != null:
                view.Notice = view.Annotations.Obstacle;
                return true;
            case ViewCommand.ToggleBookmark:
                view.ToggleBookmark();
                DropSelection(view);
                return true;
            case ViewCommand.Cancel:
                return CancelAnnotating(view);
            default:
                return false;
        }
    }

    // Marks the selected text at once, or else takes up the tool or puts it down.
    private void UseTool(DocumentView view, AnnotationKind kind)
    {
        if (view.Annotations.Obstacle != null)
        {
            view.Notice = view.Annotations.Obstacle;
            return;
        }

        if (view.Text.Selection is { IsEmpty: false } selection && (kind.IsTextMarkup() || kind == AnnotationKind.Note))
        {
            if (kind == AnnotationKind.Note)
            {
                NoteOnSelection(view, selection);
            }
            else
            {
                view.Annotations.Mark(kind, selection, _settings.Tools[kind].Color);
            }

            DropSelection(view);
            return;
        }

        view.Annotations.Select(null);
        TakeTool(_tool?.Kind == kind ? null : new Tool(kind, _settings.Tools[kind]));
    }

    private void TakeTool(Tool? tool)
    {
        _tool = tool;
        _pointer = _view == null ? null : NewPointer(_view);
        Resize(); // the bar comes with the tool
    }

    private void DropSelection(DocumentView view)
    {
        view.Text.Deselect();
        _selectionBar = null;
    }

    // Changes the selected annotation or the tool in hand, and is remembered for that kind.
    private void SetStyle(DocumentView view, Func<ToolStyle, ToolStyle> change)
    {
        if (StyledKind is not { } kind)
        {
            return;
        }

        var style = change(_settings.Tools[kind]);
        if (_tool == null && view.Annotations.Selected is { } selected)
        {
            view.Annotations.Change(selected, color: style.Color);
        }
        else
        {
            _tool = new Tool(kind, style);
            _pointer!.Tool = _tool;
        }

        Change(_settings with { Tools = _settings.Tools.With(kind, style) });
    }

    // One thing at a time: the drag, the tool, then the selected annotation.
    private bool CancelAnnotating(DocumentView view)
    {
        if (_pointer is { IsDragging: true })
        {
            PInvoke.ReleaseCapture(); // which cancels the drag
            return true;
        }

        if (_tool != null)
        {
            TakeTool(null);
            return true;
        }

        var hadSelected = view.Annotations.Selected != null;
        view.Annotations.Select(null);
        return hadSelected;
    }

    private void FinishDrawing(DocumentView view, Draft draft)
    {
        var box = draft.Box;
        switch (draft.Tool.Kind)
        {
            case AnnotationKind.Note:
                view.Annotations.DropDraft();
                EditText(view, draft.Page, new RectangleF(draft.Start, SizeF.Empty), string.Empty, text =>
                {
                    if (text.Length > 0)
                    {
                        view.Annotations.Add(new NewAnnotation(AnnotationKind.Note, draft.Page, [draft.Start], draft.Tool.Style.Color, Text: text));
                    }
                });
                break;
            case AnnotationKind.TextBox:
                view.Annotations.DropDraft();
                AddTextBox(view, draft);
                break;
            default:
                if (Math.Max(box.Width, box.Height) < SmallestShape)
                {
                    view.Annotations.DropDraft();
                }
                else
                {
                    view.Annotations.Add(draft.Finished());
                }

                break;
        }
    }

    // A click makes one of the usual size.
    private void AddTextBox(DocumentView view, Draft draft)
    {
        const float Least = (TextBoxFontSize * TextBoxLine) + TextBoxPadding;
        var (box, page) = (draft.Box, view.Viewport.UnturnedSize(draft.Page));
        var width = box.Width < TextBoxFontSize ? NewTextBoxWidth : box.Width;
        var area = new RectangleF(Math.Max(0, Math.Min(box.X, page.Width - width)), Math.Max(0, Math.Min(box.Y, page.Height - Least)), Math.Min(width, page.Width), Math.Max(box.Height, Least));
        EditTextBox(view, draft.Page, area, string.Empty, (text, grown) =>
        {
            if (text.Length > 0)
            {
                view.Annotations.Add(new NewAnnotation(AnnotationKind.TextBox, draft.Page, [grown.Location, new PointF(grown.Right, grown.Bottom)], draft.Tool.Style.Color, Text: text));
            }
        });
    }

    private void NoteOnSelection(DocumentView view, TextSelection selection)
    {
        var line = view.Text.TextOf(selection.End.Page).Boxes(selection.On(selection.End.Page)).LastOrDefault();
        EditText(view, selection.End.Page, line, string.Empty, text =>
        {
            if (text.Length > 0)
            {
                view.Annotations.Mark(AnnotationKind.Highlight, selection, _settings.Tools[AnnotationKind.Highlight].Color, text);
            }
        });
    }

    private void EditText(DocumentView view, Annotation annotation)
    {
        if (annotation.Kind == AnnotationKind.TextBox)
        {
            EditTextBox(view, annotation.Page, annotation.Area, annotation.Text, (text, area) =>
            {
                if (text != annotation.Text)
                {
                    view.Annotations.Change(annotation, text: text, area: area);
                }
            });
            return;
        }

        EditText(view, annotation.Page, annotation.Area, annotation.Text, text =>
        {
            if (text != annotation.Text)
            {
                view.Annotations.Change(annotation, text: text);
            }
        });
    }

    private void EditText(DocumentView view, int page, RectangleF area, string text, Action<string> accept) =>
        StartEditing(new TextEditing(NewEditor(), new TextPainter(_dpiScale), view, page, area, IsTextBox: false, accept), text);

    // Typed in place, at the size it will have. The box grows with its text.
    private void EditTextBox(DocumentView view, int page, RectangleF area, string text, Action<string, RectangleF> accept)
    {
        var scale = view.Viewport.Layout[page].Scale;
        var font = new TextPainter(scale, TextBoxFontSize, "Arial");
        StartEditing(new TextEditing(NewEditor(), font, view, page, area, IsTextBox: true, typed =>
        {
            var lines = Math.Ceiling(font.Measure(typed, (int)((area.Width - (2 * TextBoxPadding)) * scale)).Height / (double)font.LineHeight);
            accept(typed, area with { Height = Math.Max(area.Height, (float)(lines * TextBoxFontSize * TextBoxLine) + TextBoxPadding) });
        }), text);
    }

    private InlineEdit NewEditor() => new(Handle, PInvoke.ES_MULTILINE | PInvoke.ES_AUTOVSCROLL, TextKey, lostFocus: () => EndEditing(accept: true));

    private void StartEditing(TextEditing editing, string text)
    {
        EndEditing(accept: true);
        _editing = editing;
        editing.Editor.Text = text.Replace("\n", "\r\n", StringComparison.Ordinal);
        PlaceEditor();
        editing.Editor.Show();
        editing.Editor.MoveToEnd();
    }

    private Rectangle EditorFrame(TextEditing editing)
    {
        var (area, box) = (PageArea(), editing.View.Viewport.ToScreen(editing.Page, editing.Area));
        box.Offset(area.Location);
        if (editing.IsTextBox)
        {
            return Rectangle.Intersect(box with { Height = Math.Max(box.Height, 3 * editing.Font.LineHeight) }, area);
        }

        int width = Math.Min((int)(EditorWidth * _dpiScale), area.Width), height = Math.Min((int)(EditorHeight * _dpiScale), area.Height), gap = (int)(6 * _dpiScale);
        var top = box.Bottom + gap + height <= area.Bottom ? box.Bottom + gap : box.Top - gap - height;
        return new Rectangle(Math.Clamp(box.Left, area.Left, area.Right - width), Math.Clamp(top, area.Top, area.Bottom - height), width, height);
    }

    private void PlaceEditor()
    {
        if (_editing != null)
        {
            var field = EditorFrame(_editing);
            var padding = -(int)((_editing.IsTextBox ? 2 : 8) * _dpiScale);
            field.Inflate(padding, padding);
            _editing.Editor.Fill(field, _editing.Font);
        }
    }

    private void EndEditing(bool accept)
    {
        if (_editing is not { } editing)
        {
            return;
        }

        _editing = null; // first: hiding the box takes the focus away, which leads back here
        var text = editing.Editor.Text.Replace("\r\n", "\n", StringComparison.Ordinal).Trim();
        editing.Editor.Hide();
        if (accept)
        {
            editing.Accept(text);
        }

        editing.Font.Dispose();
        PInvoke.PostMessage(Handle, WmEditorDone, (nuint)(nint)editing.Editor.Handle.Value, 0);
        _finishedEditors.Add(editing.Editor);
        Redraw();
    }

    // An edit box can't be destroyed while it is still handling the key or the focus change that ended it.
    private const uint WmEditorDone = PInvoke.WM_APP + 1;

    private readonly List<InlineEdit> _finishedEditors = [];

    private void DropFinishedEditors()
    {
        _finishedEditors.ForEach(e => e.Dispose());
        _finishedEditors.Clear();
    }

    // Ctrl+Enter accepts, Esc gives up; Enter alone starts a new line.
    private bool TextKey(int key)
    {
        var command = KeyMap.Find(key, IsDown(VkControl), IsDown(VkShift));
        if (command == ViewCommand.Cancel || (key == VkReturn && IsDown(VkControl)))
        {
            EndEditing(accept: command != ViewCommand.Cancel);
            return true;
        }

        if (command == ViewCommand.Save)
        {
            EndEditing(accept: true);
            Run(ViewCommand.Save);
            return true;
        }

        return RunWindowKey(key);
    }

    private void DrawAnnotating(DibSurface frame, Rectangle area, DocumentView view)
    {
        view.Annotations.Draw(frame, area, _palette, _dpiScale);
        if (SelectionItems is { Count: > 0 } items)
        {
            var color = _selectionBar == null ? view.Annotations.Selected?.Color ?? 0 : 0;
            SelectionBar.Draw(frame, area, items, _dpiScale, _palette, color, _hover.OnSelectionBar ? _hover.Command : null);
        }

        if (_editing is { } editing)
        {
            var box = EditorFrame(editing);
            frame.Fill(box, _palette.Accent);
            box.Inflate(-1, -1);
            frame.Fill(box, _palette.Field);
        }
        else if (_hover.Annotation is { Text.Length: > 0, Kind: not AnnotationKind.TextBox } hovered && hovered != view.Annotations.Selected)
        {
            DrawBubble(frame, area, view, hovered);
        }

        if (view.Notice is { } notice)
        {
            var strip = NoticeStrip;
            frame.Fill(strip, _palette.Field);
            var close = NoticeItems[0];
            if (_hover.Command == close.Command)
            {
                frame.Fill(Rectangle.Intersect(close.Bounds, area), _palette.Hover);
            }

            Icons.Draw(close.Command, frame.Pixels(), frame.Size.Width, area, close.Bounds, _dpiScale, _palette.Icon);
            var text = Rectangle.FromLTRB(strip.Left + (int)(12 * _dpiScale), strip.Top, close.Bounds.Left, strip.Bottom);
            _text.Draw(frame.Dc, notice, text, _palette.Icon, DRAW_TEXT_FORMAT.DT_LEFT);
        }
    }

    private void DrawBubble(DibSurface frame, Rectangle area, DocumentView view, Annotation annotation)
    {
        var padding = (int)(8 * _dpiScale);
        var size = _text.Measure(annotation.Text, Math.Max(1, Math.Min((int)(BubbleWidth * _dpiScale), area.Width - (2 * padding))));
        int width = size.Width + (2 * padding), height = Math.Min(size.Height + (2 * padding), area.Height);
        var target = view.Viewport.ToScreen(annotation.Page, annotation.Area);
        target.Offset(area.Location);
        var top = target.Bottom + padding + height <= area.Bottom ? target.Bottom + padding : target.Top - padding - height;
        var box = new Rectangle(Math.Clamp(target.Left, area.Left, Math.Max(area.Left, area.Right - width)), Math.Clamp(top, area.Top, area.Bottom - height), width, height);
        frame.Fill(Rectangle.Intersect(box, area), _palette.Thumb);
        box.Inflate(-1, -1);
        frame.Fill(Rectangle.Intersect(box, area), _palette.Bar);
        box.Inflate(1 - padding, 1 - padding);
        _text.DrawLines(frame.Dc, annotation.Text, Rectangle.Intersect(box, area), _palette.Icon);
    }

    // True if the document can be closed at once.
    private bool AskToSave(DocumentView view)
    {
        if (view.IsSaving || view.Annotations.IsWaiting)
        {
            _closing[view] = view.IsSaving;
            return false;
        }

        if (!view.Annotations.HasChanges)
        {
            return true;
        }

        Activate(_tabs.IndexOf(view));
        var choice = _actions.AskToSave(Handle, new SaveQuestion($"Save the changes to {Path.GetFileName(view.Path)}?", "Your annotations and bookmarks are lost if you don't save them.", "&Save", "&Don't save"));
        if (choice == SaveChoice.Save)
        {
            view.Save();
            _closing[view] = true;
        }

        return choice == SaveChoice.Other;
    }

    // Asks for every document before closing any, so cancelling leaves all of them open.
    private bool CanCloseWindow()
    {
        EndEditing(accept: true);
        var canClose = true;
        foreach (var view in _tabs.ToList())
        {
            if (!AskToSave(view))
            {
                if (!_closing.ContainsKey(view))
                {
                    _closing.Clear();
                    return false;
                }

                canClose = false;
            }
        }

        _closesWindow = !canClose;
        return canClose;
    }

    private void SaveCopy(DocumentView view)
    {
        var suggested = Path.Combine(Path.GetDirectoryName(view.Path)!, $"{Path.GetFileNameWithoutExtension(view.Path)} (copy).pdf");
        if (_actions.PickCopy(Handle, suggested) is { } path)
        {
            view.SaveCopy(path);
        }
    }

    // Saves that may do more than the reader expects wait for an answer.
    private void AskAboutRisks()
    {
        while (_tabs.Find(t => t.Risk != null) is { } view)
        {
            var risk = view.TakeRisk();
            var name = Path.GetFileName(view.Path);
            var question = risk == SaveRisk.Signed
                ? new SaveQuestion($"{name} is signed. Save into it anyway?", "The signature stays, but other readers may report that the document was changed after signing.", "&Save anyway", "Save a &copy")
                : new SaveQuestion($"{name} is damaged. Write it anew?", "Pagelet can read it, but saving means replacing the whole file with a repaired one. Saving a copy leaves this file alone.", "&Write anew", "Save a &copy");
            var choice = _actions.AskToSave(Handle, question);
            view.AnswerRisk(choice == SaveChoice.Save);
            if (choice == SaveChoice.Other)
            {
                SaveCopy(view);
            }
        }
    }

    private void FinishClosing()
    {
        foreach (var (view, wasSaved) in _closing.Where(c => !c.Key.IsSaving && !c.Key.Annotations.IsWaiting).ToList())
        {
            _closing.Remove(view);
            var canClose = !view.Annotations.HasChanges || (!wasSaved && AskToSave(view));
            if (_closing.ContainsKey(view))
            {
                continue; // the reader chose to save first
            }

            if (!canClose)
            {
                // The reason is on screen; nothing is closed that isn't saved.
                _closing.Clear();
                _closesWindow = false;
            }
            else if (!_closesWindow)
            {
                Close(view);
            }
        }

        if (_closesWindow && _closing.Count == 0)
        {
            PInvoke.DestroyWindow(Handle);
        }
    }
}