using System.Drawing;
using Pagelet.Annotations;
using Pagelet.Navigation;
using Pagelet.Selection;

namespace Pagelet.Viewer;

internal enum PointerShape
{
    Arrow,
    Text,
    ClosedHand,
    Link,
    Resize,
    ResizeHeight,
    ResizeFalling,
    ResizeRising,
    Cross,
    Move,
}

// What a click or a drag came to: at most one of them.
internal readonly record struct PointerResult(PageLink? Link, Annotation? Annotation, Draft? Draft, bool WasSelected);

// The one pointer: the tool, or else what is under it when the button goes down, decides what a drag does.
// Points are relative to the page area.
internal sealed class PagePointer(Viewport viewport, TextLayer text, AnnotationLayer annotations, float dpiScale, TimeSpan doubleClick)
{
    private const float ClickSlack = 4;
    private const float EdgeZone = 24;
    private const float EdgeSpeed = 0.35f;

    private enum Drag
    {
        None,
        MovePage,
        SelectText,
        Draw,
        MoveAnnotation,
        ResizeAnnotation,
    }

    private Drag _drag;
    private Point _start;
    private Point _at;
    private double _startX;
    private double _startY;
    private bool _moved;
    private PageLink? _pressedLink;
    private Annotation? _pressed;
    private Grip _grip;
    private bool _wasSelected;
    private int _clicks;
    private TimeSpan? _lastPress;

    public Tool? Tool { get; set; }

    public bool IsDragging => _drag != Drag.None;

    public bool IsSelecting => _drag == Drag.SelectText;

    // Selecting with the pointer at an edge of the window: ScrollAtEdge should be called repeatedly.
    public bool IsAtEdge => _drag == Drag.SelectText && _moved && !BeyondEdge.IsEmpty;

    private Size BeyondEdge
    {
        get
        {
            var zone = (int)(EdgeZone * dpiScale);
            return new Size(Beyond(_at.X, viewport.Size.Width), Beyond(_at.Y, viewport.Size.Height));

            int Beyond(int at, int length) => Math.Min(0, at - zone) + Math.Max(0, at - (length - zone));
        }
    }

    public PointerShape ShapeAt(Point at)
    {
        if (IsDragging)
        {
            return _drag switch
            {
                Drag.MovePage => PointerShape.ClosedHand,
                Drag.Draw => PointerShape.Cross,
                Drag.MoveAnnotation => PointerShape.Move,
                Drag.ResizeAnnotation => annotations.ShapeOf(_grip),
                _ => PointerShape.Text,
            };
        }

        if (Tool != null)
        {
            return Tool.Kind.IsTextMarkup() ? PointerShape.Text : PointerShape.Cross;
        }

        if (annotations.GripAt(at, dpiScale) is { } grip)
        {
            return annotations.ShapeOf(grip);
        }

        if (annotations.CanMove(annotations.At(at, dpiScale)))
        {
            return PointerShape.Move;
        }

        if (text.LinkAt(at) != null)
        {
            return PointerShape.Link;
        }

        return text.IsOnText(at) ? PointerShape.Text : PointerShape.Arrow;
    }

    public void Press(Point at, bool extend, TimeSpan time)
    {
        _clicks = _clicks < 3 && time - _lastPress <= doubleClick && IsNear(at) ? _clicks + 1 : 1;
        (_lastPress, _start, _at, _startX, _startY, _moved) = (time, at, at, viewport.X, viewport.Y, false);
        (_pressedLink, _pressed) = (null, null);
        if (Tool != null)
        {
            PressWithTool(Tool, at);
            return;
        }

        if (!extend && annotations.GripAt(at, dpiScale) is { } grip)
        {
            (_drag, _grip) = (Drag.ResizeAnnotation, grip);
            annotations.BeginResize(grip, at);
            return;
        }

        (_pressedLink, _pressed) = extend ? (null, null) : (text.LinkAt(at), annotations.At(at, dpiScale));
        _wasSelected = _pressed != null && annotations.Selected == _pressed;
        annotations.Select(null);
        if (annotations.CanMove(_pressed))
        {
            _drag = Drag.MoveAnnotation;
            annotations.BeginMove(_pressed!, at);
        }
        else if (extend && text.Selection != null)
        {
            _drag = Drag.SelectText;
            text.ExtendSelection(at);
        }
        else if (text.IsOnText(at))
        {
            _drag = Drag.SelectText;
            text.Select(at, _clicks switch { 1 => TextUnit.Letter, 2 => TextUnit.Word, _ => TextUnit.Line });
        }
        else
        {
            _drag = Drag.MovePage;
        }
    }

    private void PressWithTool(Tool tool, Point at)
    {
        if (tool.Kind.IsTextMarkup())
        {
            _drag = Drag.SelectText;
            text.Select(at, TextUnit.Letter);
        }
        else
        {
            _drag = Drag.Draw;
            annotations.BeginDraft(tool, at);
        }
    }

    public void Move(Point at)
    {
        _at = at;
        _moved |= !IsNear(at);
        if (_drag == Drag.MovePage)
        {
            viewport.DragTo(_startX - (at.X - _start.X), _startY - (at.Y - _start.Y));
        }
        else if (_drag == Drag.SelectText && _moved)
        {
            text.ExtendSelection(at);
        }
        else if (_drag == Drag.Draw)
        {
            annotations.ExtendDraft(at);
        }
        else if (_drag == Drag.MoveAnnotation && _moved)
        {
            annotations.ContinueMove(at);
        }
        else if (_drag == Drag.ResizeAnnotation && _moved)
        {
            annotations.ContinueResize(at);
        }
    }

    public void ScrollAtEdge()
    {
        viewport.DragTo(viewport.X + (BeyondEdge.Width * EdgeSpeed), viewport.Y + (BeyondEdge.Height * EdgeSpeed));
        text.ExtendSelection(_at);
    }

    public PointerResult Release()
    {
        if (_drag == Drag.MovePage && !_moved)
        {
            text.Deselect();
        }

        // A note lies on top of a link, but a marked link is still there to be followed.
        // A double click on marked text still selects the word.
        var isStill = IsDragging && !_moved;
        var isClick = isStill && _clicks == 1;
        var annotation = _pressed is { IsMovable: true } ? isStill : isClick && _pressed is { IsEditable: true } && _pressedLink == null;
        var result = new PointerResult(isClick && !annotation ? _pressedLink : null, annotation ? _pressed : null, _drag == Drag.Draw ? annotations.FinishDraft() : null, _wasSelected);
        if (_drag == Drag.MoveAnnotation && _moved)
        {
            annotations.FinishMove();
            annotations.Select(_pressed);
        }
        else if (_drag == Drag.ResizeAnnotation && _moved)
        {
            annotations.FinishResize();
        }

        _drag = Drag.None;
        Cancel();
        return result;
    }

    // Without an effect once the button was released.
    public void Cancel()
    {
        if (_drag == Drag.Draw)
        {
            annotations.DropDraft();
        }

        annotations.CancelMove();
        annotations.CancelResize();
        (_drag, _pressedLink, _pressed) = (Drag.None, null, null);
    }

    private bool IsNear(Point at) => Math.Abs(at.X - _start.X) <= ClickSlack * dpiScale && Math.Abs(at.Y - _start.Y) <= ClickSlack * dpiScale;
}