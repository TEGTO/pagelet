using System.Drawing;
using Pagelet.Document;
using Pagelet.Native;
using Pagelet.Selection;
using Pagelet.Viewer;

namespace Pagelet.Annotations;

// The annotations of one document: what is known of them, which one is selected, and every change to them.
// Points are relative to the page area, as in the viewport.
internal sealed class AnnotationLayer(DocumentWorker worker, Viewport viewport)
{
    private const float ClickSlack = 4;
    private const float FrameWidth = 1.5f;
    private const int FrameDistance = 3;
    private const float ArrowHead = 5;
    private const int GripSize = 7;
    private const int GripReach = 7;
    private const int RoomForMiddleGrip = 40;

    private readonly SortedDictionary<int, Annotation[]> _pages = [];
    private IReadOnlyList<Annotation>? _all;
    private (int Page, int Id)? _selected;
    private (Annotation Annotation, PointF Start, SizeF Distance)? _moving;
    private (Annotation Annotation, Grip Grip, PointF Start, RectangleF Box)? _resizing;
    private bool _isDrawing;
    private bool _isListing;
    private int _unanswered;
    private bool _canUndo;
    private bool _isKept;

    // Why nothing can be changed, or null.
    public string? Obstacle { get; set; }

    // Written into new ones; empty for the name of the Windows user.
    public string Author { get; set; } = string.Empty;

    // Every page has been looked at, not only those that were on screen.
    public bool IsListed { get; private set; }

    public bool CanUndo => _canUndo || _unanswered > 0;

    public bool CanRedo { get; private set; }

    // Only the worker's answer tells whether the last edits are stored.
    public bool IsWaiting => _unanswered > 0;

    // Something would be lost if the document were closed now.
    public bool HasChanges => IsWaiting || (_canUndo && !_isKept);

    // Shown, but only stored outside the PDF, though they may go into it.
    public bool HasKeptChanges { get; private set; }

    public bool CanSave => HasChanges || HasKeptChanges;

    // By page, then from top to bottom.
    public IReadOnlyList<Annotation> All => _all ??= [.. _pages.Values.SelectMany(p => p.OrderBy(a => a.Area.Top).ThenBy(a => a.Area.Left))];

    public Annotation? Selected => _selected is var (page, id) ? Array.Find(On(page), a => a.Id == id) : null;

    // Stays after it is finished until the page shows it.
    public Draft? Draft { get; private set; }

    public bool IsMoving => _moving != null;

    public bool CanMove(Annotation? annotation) => Obstacle == null && annotation is { IsMovable: true };

    public Annotation[] On(int page) => _pages.GetValueOrDefault(page, []);

    public void Set(int page, Annotation[] annotations)
    {
        _pages[page] = annotations;
        _all = null;
    }

    public void List()
    {
        if (!_isListing)
        {
            _isListing = true;
            worker.ListAnnotations();
        }
    }

    public void CompleteList() => IsListed = true;

    public void Apply(PagesEdited edited)
    {
        _unanswered--;
        (_canUndo, CanRedo, _isKept) = (edited.CanUndo, edited.CanRedo, edited.IsKept);
        foreach (var page in edited.Pages)
        {
            Set(page.Page, page.Annotations);
        }
    }

    public void ApplyFailure()
    {
        _unanswered--;
        Draft = null;
    }

    public void ApplyKept() => HasKeptChanges = true;

    public void ApplySave(bool isKept)
    {
        (_isKept, HasKeptChanges) = (isKept, false);
        if (!isKept)
        {
            (_canUndo, CanRedo) = (false, false); // the document was opened anew
        }
    }

    public void ToggleBookmark(int page, float y, string? title)
    {
        _unanswered++;
        worker.ToggleBookmark(page, y, title);
    }

    // The page on screen has everything that was done to it.
    public void ShowDone(int page)
    {
        if (Draft?.Page == page && _unanswered == 0 && !_isDrawing)
        {
            Draft = null;
        }
    }

    // The topmost one a click there is meant for.
    public Annotation? At(Point at, float dpiScale)
    {
        if (viewport.IsEmpty)
        {
            return null;
        }

        var (page, point) = viewport.ToPage(at);
        return Array.FindLast(On(page), a => a.Touches(point, ClickSlack * dpiScale / viewport.Layout[page].Scale));
    }

    public void Select(Annotation? annotation) => _selected = annotation == null ? null : (annotation.Page, annotation.Id);

    public void BeginDraft(Tool tool, Point at)
    {
        var (page, _) = viewport.ToPage(at);
        (Draft, _isDrawing) = (new Draft(tool, page, viewport.ToPage(page, at)), true);
    }

    public void ExtendDraft(Point at) => Draft!.MoveTo(viewport.ToPage(Draft.Page, at));

    public Draft FinishDraft()
    {
        _isDrawing = false;
        return Draft!;
    }

    public void DropDraft() => (Draft, _isDrawing) = (null, false);

    public void BeginMove(Annotation annotation, Point at) => _moving = (annotation, viewport.ToPage(annotation.Page, at), SizeF.Empty);

    // As far as the page allows.
    public void ContinueMove(Point at)
    {
        if (_moving is not var (annotation, start, _))
        {
            return;
        }

        var (to, page, area) = (viewport.ToPage(annotation.Page, at), viewport.UnturnedSize(annotation.Page), annotation.Area);
        _moving = (annotation, start, new SizeF(Within(to.X - start.X, area.Left, area.Right, page.Width), Within(to.Y - start.Y, area.Top, area.Bottom, page.Height)));

        static float Within(float distance, float from, float to, float length) => Math.Clamp(distance, Math.Min(0, -from), Math.Max(0, length - to));
    }

    public void FinishMove()
    {
        if (_moving is var (annotation, _, distance) && !distance.IsEmpty)
        {
            Edit(annotation.Page, d => d.Move(annotation, distance));
        }

        _moving = null;
    }

    public void CancelMove() => _moving = null;

    // One of the selected annotation.
    public Grip? GripAt(Point at, float dpiScale)
    {
        var reach = GripReach * dpiScale;
        return Grips(dpiScale).Where(g => Math.Abs(g.At.X - at.X) <= reach && Math.Abs(g.At.Y - at.Y) <= reach).Select(g => (Grip?)g.Grip).FirstOrDefault();
    }

    public PointerShape ShapeOf(Grip grip)
    {
        if (Selected is not { } selected || selected.Kind == AnnotationKind.Arrow)
        {
            return PointerShape.Cross;
        }

        return Outwards(selected, grip) switch
        {
            { Height: 0 } => PointerShape.Resize,
            { Width: 0 } => PointerShape.ResizeHeight,
            var way when way.Width == way.Height => PointerShape.ResizeFalling,
            _ => PointerShape.ResizeRising,
        };
    }

    public void BeginResize(Grip grip, Point at) => _resizing = Selected is { } selected ? (selected, grip, viewport.ToPage(selected.Page, at), Grip.Box(selected)) : null;

    public void ContinueResize(Point at)
    {
        if (_resizing is var (annotation, grip, start, _))
        {
            var to = viewport.ToPage(annotation.Page, at);
            _resizing = (annotation, grip, start, grip.Drag(annotation, new SizeF(to.X - start.X, to.Y - start.Y), viewport.UnturnedSize(annotation.Page)));
        }
    }

    public void FinishResize()
    {
        if (_resizing is var (annotation, _, _, box) && box != Grip.Box(annotation))
        {
            Change(annotation, area: box);
        }

        _resizing = null;
    }

    public void CancelResize() => _resizing = null;

    public void Add(NewAnnotation annotation) => Edit(annotation.Page, d => d.Add(annotation with { Author = Author }));

    public void Mark(AnnotationKind kind, TextSelection selection, uint color, string text = "")
    {
        _unanswered++;
        worker.Mark(kind, selection, color, text, Author);
    }

    public void Change(Annotation annotation, uint? color = null, string? text = null, RectangleF? area = null) =>
        Edit(annotation.Page, d => d.Change(annotation, color, text, area));

    public void Delete(Annotation annotation) => Edit(annotation.Page, d => d.Delete(annotation));

    public void Undo(bool redo)
    {
        if (redo ? CanRedo : CanUndo)
        {
            _unanswered++;
            worker.Undo(redo);
        }
    }

    public void Draw(DibSurface frame, Rectangle area, Palette palette, float dpiScale)
    {
        if (Draft != null)
        {
            DrawDraft(frame, area, palette, Draft);
        }

        if (_resizing is var (resized, _, _, box))
        {
            DrawResized(frame, area, palette, dpiScale, resized, box);
        }
        else if (_moving is var (annotation, _, distance))
        {
            Outline(frame, area, viewport.ToScreen(annotation.Page, new RectangleF(annotation.Area.Location + distance, annotation.Area.Size)), palette, dpiScale);
        }
        else if (Selected is { } selected)
        {
            Outline(frame, area, viewport.ToScreen(selected.Page, selected.Area), palette, dpiScale);
            DrawGrips(frame, area, palette, dpiScale);
        }
    }

    public void Edit(int page, Action<PdfDocument> change)
    {
        _unanswered++;
        worker.Edit(page, page, change);
    }

    private void DrawResized(DibSurface frame, Rectangle area, Palette palette, float dpiScale, Annotation annotation, RectangleF box)
    {
        if (annotation.Kind != AnnotationKind.Arrow)
        {
            Outline(frame, area, viewport.ToScreen(annotation.Page, box), palette, dpiScale);
            return;
        }

        var line = Array.ConvertAll([box.Location, new PointF(box.Right, box.Bottom)], p => viewport.ToScreen(annotation.Page, p) + new Size(area.Location));
        Strokes.Draw(frame.Pixels(), frame.Size.Width, area, line, Math.Max(1, annotation.Width * viewport.Layout[annotation.Page].Scale), palette.Accent);
    }

    private void DrawGrips(DibSurface frame, Rectangle area, Palette palette, float dpiScale)
    {
        var (side, line) = ((int)(GripSize * dpiScale), Math.Max(1, (int)dpiScale));
        foreach (var (_, at) in Grips(dpiScale))
        {
            var box = new Rectangle((int)at.X + area.X - (side / 2), (int)at.Y + area.Y - (side / 2), side, side);
            frame.Fill(Rectangle.Intersect(box, area), palette.Accent);
            box.Inflate(-line, -line);
            frame.Fill(Rectangle.Intersect(box, area), palette.Bar);
        }
    }

    // On the frame around the selected annotation, but at the very ends of an arrow.
    private IEnumerable<(Grip Grip, PointF At)> Grips(float dpiScale)
    {
        if (viewport.IsEmpty || Obstacle != null || Selected is not { } selected)
        {
            return [];
        }

        var (box, screen) = (Grip.Box(selected), viewport.ToScreen(selected.Page, selected.Area));
        var (distance, room) = (selected.Kind == AnnotationKind.Arrow ? 0 : FrameDistance * dpiScale, RoomForMiddleGrip * dpiScale);
        return Grip.Of(selected)
            .Select(g => (Grip: g, Way: Outwards(selected, g)))
            .Where(g => selected.Kind == AnnotationKind.Arrow || ((g.Way.Width != 0 || screen.Width >= room) && (g.Way.Height != 0 || screen.Height >= room)))
            .Select(g => (g.Grip, viewport.ToScreen(selected.Page, g.Grip.On(box)) + new SizeF(g.Way.Width * distance, g.Way.Height * distance)));
    }

    // Which way on the screen the grip lies from the middle: -1, 0 or 1. The view may be rotated.
    private Size Outwards(Annotation annotation, Grip grip)
    {
        var unit = new RectangleF(0, 0, 100, 100);
        var (from, to) = (viewport.ToScreen(annotation.Page, default(Grip).On(unit)), viewport.ToScreen(annotation.Page, grip.On(unit)));
        return new Size(Math.Sign(MathF.Round(to.X - from.X)), Math.Sign(MathF.Round(to.Y - from.Y)));
    }

    private void DrawDraft(DibSurface frame, Rectangle area, Palette palette, Draft draft)
    {
        var scale = viewport.Layout[draft.Page].Scale;
        var width = Math.Max(1, draft.Tool.Style.Width * scale);
        var points = draft.Points.Select(OnScreen).ToList();
        switch (draft.Tool.Kind)
        {
            case AnnotationKind.Rectangle or AnnotationKind.TextBox:
                PointF from = points[0], to = points[^1];
                points = [from, new(to.X, from.Y), to, new(from.X, to.Y), from];
                break;
            case AnnotationKind.Arrow:
                points.AddRange(Head(points[0], points[^1], width));
                break;
            case AnnotationKind.Note:
                return;
        }

        // One stroke at a time: each only touches the pixels around it, however long the line gets.
        for (var i = 1; i < points.Count; i++)
        {
            Strokes.Draw(frame.Pixels(), frame.Size.Width, area, [points[i - 1], points[i]], width, draft.Tool.Kind == AnnotationKind.TextBox ? palette.Accent : draft.Tool.Style.Color);
        }

        PointF OnScreen(PointF point)
        {
            var at = viewport.ToScreen(draft.Page, point);
            return new PointF(at.X + area.X, at.Y + area.Y);
        }
    }

    private static PointF[] Head(PointF from, PointF to, float width)
    {
        float dx = to.X - from.X, dy = to.Y - from.Y, length = MathF.Sqrt((dx * dx) + (dy * dy));
        if (length < 1)
        {
            return [];
        }

        var side = ArrowHead * width / length;
        return [new(to.X - (side * (dx + (dy / 2))), to.Y - (side * (dy - (dx / 2)))), to, new(to.X - (side * (dx - (dy / 2))), to.Y - (side * (dy + (dx / 2))))];
    }

    private static void Outline(DibSurface frame, Rectangle area, Rectangle box, Palette palette, float dpiScale)
    {
        box.Offset(area.Location);
        box.Inflate((int)(FrameDistance * dpiScale), (int)(FrameDistance * dpiScale));
        var width = Math.Max(1, (int)(FrameWidth * dpiScale));
        foreach (var side in (ReadOnlySpan<Rectangle>)[box with { Height = width }, box with { Y = box.Bottom - width, Height = width }, box with { Width = width }, box with { X = box.Right - width, Width = width }])
        {
            frame.Fill(Rectangle.Intersect(side, area), palette.Accent);
        }
    }
}