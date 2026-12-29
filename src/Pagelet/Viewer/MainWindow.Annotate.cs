using Pagelet.Annotations;
using Pagelet.Document;
using Pagelet.Native;
using Pagelet.Selection;
using System.Drawing;
using System.Globalization;
using Windows.Win32;
using Windows.Win32.Graphics.Gdi;

namespace Pagelet.Viewer;

// Tools, the selected annotation, the editor for annotation texts, and saving.
internal sealed unsafe partial class MainWindow
{
    private const float TextBoxLine = 1.2f;
    private const float TextBoxPadding = 4;
    private const float NewTextBoxWidth = 200;
    private const float SmallestShape = 3;
    private const float LeastTextSize = 4;
    private const float LeastLineWidth = 0.25f;
    private const float MostPoints = 100;
    private const int NoticeHeight = 30;

    // Closed once the worker has answered. True after a save, false while an edit is still on its way.
    private readonly Dictionary<DocumentView, bool> _closing = [];
    // In points; the size is that of the icon.
    private const float NoteSize = 20;
    private const float NoteGap = 4;

    private bool _closesWindow;
    private Tool? _tool;
    private TextEditing? _editing;

    // The text of an annotation being typed. Area is that of the annotation. Without a note it is a text box.
    private sealed record TextEditing(InlineEdit Editor, TextPainter Font, DocumentView View, int Page, RectangleF Area, NoteLook? Note, Action<string> Accept);

    private sealed record NoteLook(uint Color, string Author);

    // For tests, like View.
    public AnnotationKind? ActiveTool => _tool?.Kind;

    private bool ShowsAnnotateBar => _view != null && (_tool != null || (_settings.ShowAnnotateBar && ShowsBar));

    private Rectangle AnnotateRow => new(0, Bar.Bottom, ClientSize.Width, ShowsAnnotateBar ? AnnotateBar.Height(_dpiScale) : 0);

    private AnnotationKind? StyledKind => _tool?.Kind ?? (_view?.Annotations.Selected is { IsEditable: true } selected ? selected.Kind : null);

    private StyledWidth? StyledWidth
    {
        get
        {
            if (_view?.Annotations.Selected is { IsEditable: true } selected && selected.Kind.HasWidth())
            {
                return new StyledWidth(selected.Kind, selected.Width);
            }

            return _tool?.Kind.HasWidth() == true ? new StyledWidth(_tool.Kind, _tool.Style.Width) : null;
        }
    }

    private string Author => _settings.Author.Length > 0 ? _settings.Author : Account.Name;

    // Its text would go on under the name of who made it. Without a name nobody is misquoted.
    private bool IsOthers(Annotation? annotation) => annotation is { Author.Length: > 0 } && annotation.Author != Author;

    private IReadOnlyList<BarItem> EditorItems => _editing is { Note: not null } ? [new(ViewCommand.CloseNote, NoteCard.Close(EditorFrame(_editing), _dpiScale), "Close (Ctrl+Enter)")] : [];

    private AnnotateBarState AnnotateState
    {
        get
        {
            var annotations = _view!.Annotations;
            var color = annotations.Selected is { IsEditable: true } selected ? selected.Color : _tool?.Style.Color ?? 0;
            return new AnnotateBarState(_tool?.Kind, StyledKind != null, color, StyledWidth, annotations.CanUndo, annotations.CanRedo, annotations.HasChanges, annotations.CanSave, _hover.OnSelectionBar ? null : _hover.Command);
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
                items = SelectionBar.AnnotationItems(box, PageArea().Size, _dpiScale, ShowsAnnotateBar ? null : StyledWidth?.Kind);
            }

            var origin = PageArea().Location;
            var isOthers = _selectionBar == null && IsOthers(view.Annotations.Selected);
            return [.. items.Select(i => i with { Bounds = i.Bounds with { X = i.Bounds.X + origin.X, Y = i.Bounds.Y + origin.Y }, Tip = isOthers && i.Command == ViewCommand.EditNote ? "Add your note" : i.Tip })];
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
            SetColor(view, color);
            return true;
        }

        var selected = view.Annotations is { Obstacle: null, Selected: { IsEditable: true } annotation } ? annotation : null;
        switch (command)
        {
            case ViewCommand.EditWidth:
                if (StyledWidth is { } styled)
                {
                    Edit(command, styled.Points.ToString("0.##", CultureInfo.InvariantCulture), text => SetWidth(view, ParsePoints(text)), acceptsOnLeaving: true);
                }

                return true;
            case ViewCommand.Thinner or ViewCommand.Thicker:
                if (StyledWidth is { } now)
                {
                    // With quick clicks the selected annotation does not have the last width yet.
                    var points = view.Annotations.IsWaiting ? _settings.Tools[now.Kind].Width : now.Points;
                    SetWidth(view, StepPoints(points, now.Kind, up: command == ViewCommand.Thicker));
                }

                return true;
            case ViewCommand.CustomColor:
                if (StyledKind != null && _actions.PickColor(Handle, AnnotateState.Color) is { } picked)
                {
                    SetColor(view, picked);
                }

                return true;
            case ViewCommand.EditNote when selected != null:
                if (IsOthers(selected))
                {
                    AddNoteBeside(view, selected);
                }
                else
                {
                    EditText(view, selected);
                }

                return true;
            case ViewCommand.Delete when selected != null:
                view.Annotations.Delete(selected);
                view.Annotations.Select(null);
                return true;
            case ViewCommand.Undo or ViewCommand.Redo:
                view.Annotations.Undo(redo: command == ViewCommand.Redo);
                return true;
            case ViewCommand.DiscardChanges:
                view.Annotations.Discard();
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

    // Of the selected annotation, or else of the tool in hand.
    private void SetColor(DocumentView view, uint color)
    {
        if (view.Annotations is { Obstacle: null, Selected: { IsEditable: true } selected })
        {
            view.Annotations.Change(selected, color: color);
            SetToolStyle(selected.Kind, _settings.Tools[selected.Kind] with { Color = color });
        }
        else if (_tool != null)
        {
            SetToolStyle(_tool.Kind, _tool.Style with { Color = color });
        }
    }

    // Of the same one whose width is shown. Text that no longer fits its box makes it taller.
    private void SetWidth(DocumentView view, float? points)
    {
        if (StyledWidth is not { } styled || points == null)
        {
            return;
        }

        var width = Math.Clamp(points.Value, styled.Kind == AnnotationKind.TextBox ? LeastTextSize : LeastLineWidth, MostPoints);
        if (width.Equals(styled.Points))
        {
            return;
        }

        if (view.Annotations is { Obstacle: null, Selected: { IsEditable: true } selected } && selected.Kind.HasWidth())
        {
            RectangleF? area = selected.Kind == AnnotationKind.TextBox ? FitText(view, selected.Page, selected.Area, selected.Text, width) : null;
            view.Annotations.Change(selected, width: width, area: area);
        }

        SetToolStyle(styled.Kind, _settings.Tools[styled.Kind] with { Width = width });
    }

    // To the next whole number, or for thin lines the next quarter.
    internal static float StepPoints(float points, AnnotationKind kind, bool up)
    {
        var isThin = kind != AnnotationKind.TextBox && (up ? points < 1 : points <= 1);
        var step = isThin ? LeastLineWidth : 1;
        return step * (up ? MathF.Floor(points / step) + 1 : MathF.Ceiling(points / step) - 1);
    }

    internal static float? ParsePoints(string text)
    {
        var number = text.Replace("pt", string.Empty, StringComparison.OrdinalIgnoreCase).Replace(',', '.');
        return float.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out var points) && points > 0 ? points : null;
    }

    // Remembered for that kind, and used at once by the tool in hand.
    private void SetToolStyle(AnnotationKind kind, ToolStyle style)
    {
        if (_tool?.Kind == kind)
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
            _ = PInvoke.ReleaseCapture(); // which cancels the drag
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
                AddNote(view, draft.Page, draft.Start, draft.Tool.Style.Color);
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
                else if (draft.Tool.Kind == AnnotationKind.Pen)
                {
                    view.Annotations.Add(draft.Finished()); // not selected: the next stroke often starts inside its box
                }
                else
                {
                    view.Annotations.AddSelected(draft.Finished());
                }

                break;
        }
    }

    private void AddNote(DocumentView view, int page, PointF at, uint color) =>
        EditText(view, page, new RectangleF(at, SizeF.Empty), new NoteLook(color, Author), string.Empty, text =>
        {
            if (text.Length > 0)
            {
                view.Annotations.Add(new NewAnnotation(AnnotationKind.Note, page, [at], color, Text: text));
            }
        });

    // In the margin where the line ends, or the one that is already there from last time.
    private void AddNoteBeside(DocumentView view, Annotation theirs)
    {
        var (text, page) = (view.Text.TextOf(theirs.Page), view.Viewport.UnturnedSize(theirs.Page));
        var end = theirs.Kind.IsTextMarkup() && theirs.Lines is [.., var last] ? RectangleF.FromLTRB(last[0].X, last[0].Y, last[1].X, last[1].Y) : theirs.Area;
        var line = theirs.Kind.IsTextMarkup() ? text.Boxes(text.LineAt(new PointF(end.Right - 1, end.Top + (end.Height / 2)))) : [];
        var right = line.Select(b => b.Right).Append(end.Right).Max() + NoteGap;
        var at = new PointF(Math.Clamp(right, 0, page.Width - NoteSize), Math.Clamp(end.Top, 0, page.Height - NoteSize));
        while (Array.Find(view.Annotations.On(theirs.Page), a => a.Kind == AnnotationKind.Note && a.Area.Contains(at.X + (NoteSize / 2), at.Y + (NoteSize / 2))) is { } there)
        {
            if (!IsOthers(there))
            {
                EditText(view, there);
                return;
            }

            if (there.Area.Bottom + NoteGap > page.Height - NoteSize)
            {
                break;
            }

            at.Y = there.Area.Bottom + NoteGap;
        }

        AddNote(view, theirs.Page, at, _settings.Tools[AnnotationKind.Note].Color);
    }

    // A click makes one of the usual size.
    private void AddTextBox(DocumentView view, Draft draft)
    {
        var size = draft.Tool.Style.Width;
        var least = (size * TextBoxLine) + TextBoxPadding;
        var (box, page) = (draft.Box, view.Viewport.UnturnedSize(draft.Page));
        var width = box.Width < size ? Math.Max(NewTextBoxWidth, 5 * size) : box.Width;
        var area = new RectangleF(Math.Max(0, Math.Min(box.X, page.Width - width)), Math.Max(0, Math.Min(box.Y, page.Height - least)), Math.Min(width, page.Width), Math.Max(box.Height, least));
        EditTextBox(view, draft.Page, area, size, string.Empty, (text, grown) =>
        {
            if (text.Length > 0)
            {
                view.Annotations.AddSelected(new NewAnnotation(AnnotationKind.TextBox, draft.Page, [grown.Location, new PointF(grown.Right, grown.Bottom)], draft.Tool.Style.Color, size, text));
            }
        });
    }

    private void NoteOnSelection(DocumentView view, TextSelection selection)
    {
        var line = view.Text.TextOf(selection.End.Page).Boxes(selection.On(selection.End.Page)).LastOrDefault();
        var color = _settings.Tools[AnnotationKind.Highlight].Color;
        EditText(view, selection.End.Page, line, new NoteLook(color, Author), string.Empty, text =>
        {
            if (text.Length > 0)
            {
                view.Annotations.Mark(AnnotationKind.Highlight, selection, color, text);
            }
        });
    }

    private void EditText(DocumentView view, Annotation annotation)
    {
        if (annotation.Kind == AnnotationKind.TextBox)
        {
            EditTextBox(view, annotation.Page, annotation.Area, annotation.Width, annotation.Text, (text, area) =>
            {
                if (text != annotation.Text)
                {
                    view.Annotations.Change(annotation, text: text, area: area);
                }
            });
            return;
        }

        EditText(view, annotation.Page, annotation.Area, LookOf(annotation), annotation.Text, text =>
        {
            if (text != annotation.Text)
            {
                view.Annotations.Change(annotation, text: text);
            }
        });
    }

    private void EditText(DocumentView view, int page, RectangleF area, NoteLook look, string text, Action<string> accept) =>
        StartEditing(new TextEditing(NewEditor(), new TextPainter(_dpiScale), view, page, area, look, accept), text);

    private static NoteLook LookOf(Annotation annotation) => new(annotation.Color, annotation.Author.Length > 0 ? annotation.Author : annotation.Kind.Name());

    // Typed in place, at the size it will have. The box grows with its text.
    private void EditTextBox(DocumentView view, int page, RectangleF area, float size, string text, Action<string, RectangleF> accept) =>
        StartEditing(new TextEditing(NewEditor(), TextBoxFont(view, page, size), view, page, area, Note: null, typed => accept(typed, FitText(view, page, area, typed, size))), text);

    private static TextPainter TextBoxFont(DocumentView view, int page, float size) => new(view.Viewport.Layout[page].Scale, size, "Arial");

    private static RectangleF FitText(DocumentView view, int page, RectangleF area, string text, float size)
    {
        using var font = TextBoxFont(view, page, size);
        var lines = Math.Ceiling(font.Measure(text, (int)((area.Width - (2 * TextBoxPadding)) * view.Viewport.Layout[page].Scale)).Height / (double)font.LineHeight);
        return area with { Height = Math.Max(area.Height, (float)(lines * size * TextBoxLine) + TextBoxPadding) };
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
        if (editing.Note == null)
        {
            return Rectangle.Intersect(box with { Height = Math.Max(box.Height, 3 * editing.Font.LineHeight) }, area);
        }

        return Beside(box, area, new Size(Math.Min((int)(NoteCard.Width * _dpiScale), area.Width), Math.Min((int)(NoteCard.Height * _dpiScale), area.Height)));
    }

    // Below what it belongs to, or above it at the bottom of the window.
    private Rectangle Beside(Rectangle target, Rectangle area, Size size)
    {
        var gap = (int)(6 * _dpiScale);
        var top = target.Bottom + gap + size.Height <= area.Bottom ? target.Bottom + gap : target.Top - gap - size.Height;
        return new Rectangle(new Point(Math.Clamp(target.Left, area.Left, Math.Max(area.Left, area.Right - size.Width)), Math.Clamp(top, area.Top, Math.Max(area.Top, area.Bottom - size.Height))), size);
    }

    private void PlaceEditor()
    {
        if (_editing != null)
        {
            var (field, padding) = (EditorFrame(_editing), -(int)(2 * _dpiScale));
            _editing.Editor.Fill(_editing.Note == null ? Rectangle.Inflate(field, padding, padding) : NoteCard.Body(field, _dpiScale), _editing.Font);
        }
    }

    private void EndEditing(bool accept)
    {
        EndRename(accept);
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
        _ = PInvoke.PostMessage(Handle, WmEditorDone, (nuint)(nint)editing.Editor.Handle.Value, 0);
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
            SelectionBar.Draw(frame, area, items, _dpiScale, _palette, color, StyledWidth, _hover.OnSelectionBar ? _hover.Command : null, _text);
        }

        if (_editing is { } editing)
        {
            var box = EditorFrame(editing);
            if (editing.Note is { } look)
            {
                NoteCard.Draw(frame, area, box, look.Color, look.Author, _dpiScale, _text);
                NoteCard.DrawClose(frame, area, box, _dpiScale, _hover.Command == ViewCommand.CloseNote);
            }
            else
            {
                frame.Fill(box, _palette.Accent);
                box.Inflate(-1, -1);
                frame.Fill(box, _palette.Field);
            }
        }
        else if (_hover.Annotation is { Text.Length: > 0, Kind: not AnnotationKind.TextBox } hovered && (hovered != view.Annotations.Selected || IsOthers(hovered)))
        {
            DrawBubble(frame, area, view, hovered);
        }

        if (view.Notice is { } notice)
        {
            var strip = NoticeStrip;
            frame.Fill(strip, _palette.Field);
            var close = NoticeItems[0];
            Icons.Draw(close.Command, frame.Pixels(), frame.Size.Width, area, close.Bounds, _dpiScale * 0.8f, _hover.Command == close.Command ? _palette.Accent : _palette.Muted);
            var text = Rectangle.FromLTRB(strip.Left + (int)(12 * _dpiScale), strip.Top, close.Bounds.Left, strip.Bottom);
            _text.Draw(frame.Dc, notice, text, _palette.Icon, DRAW_TEXT_FORMAT.DT_LEFT);
        }
    }

    private void DrawBubble(DibSurface frame, Rectangle area, DocumentView view, Annotation annotation)
    {
        var look = LookOf(annotation);
        var size = NoteCard.SizeFor(annotation.Text, look.Author, frame.Dc, area.Size, _dpiScale, _text);
        var target = view.Viewport.ToScreen(annotation.Page, annotation.Area);
        target.Offset(area.Location);
        if (annotation == view.Annotations.Selected && SelectionBarBounds is { } bar)
        {
            target = Rectangle.Union(target, bar);
        }

        var card = Beside(target, area, size);
        NoteCard.Draw(frame, area, card, look.Color, look.Author, _dpiScale, _text);
        _text.DrawLines(frame.Dc, annotation.Text, Rectangle.Intersect(NoteCard.Body(card, _dpiScale), area), NoteCard.On(_palette, look.Color).Icon);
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
        var choice = _actions.AskToSave(Handle, new SaveQuestion("Unsaved changes", $"Save the changes to {Path.GetFileName(view.Path)}?", "Your annotations and bookmarks are lost if you don't save them.", "&Save", "&Don't save"), _palette.IsDark);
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
                ? new SaveQuestion("Signed PDF", $"{name} is signed. Save into it anyway?", "The signature stays, but other readers may report that the document was changed after signing.", "&Save anyway", "Save a &copy")
                : new SaveQuestion("Damaged PDF", $"{name} is damaged. Write it anew?", "Pagelet can read it, but saving means replacing the whole file with a repaired one. Saving a copy leaves this file alone.", "&Write anew", "Save a &copy");
            var choice = _actions.AskToSave(Handle, question, _palette.IsDark);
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
            _ = _closing.Remove(view);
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
            _ = PInvoke.DestroyWindow(Handle);
        }
    }
}