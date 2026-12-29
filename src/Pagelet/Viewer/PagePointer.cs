using System.Drawing;
using Pagelet.Navigation;
using Pagelet.Selection;

namespace Pagelet.Viewer;

internal enum PointerShape
{
    Arrow,
    Text,
    OpenHand,
    ClosedHand,
    Link,
    Resize,
}

// The one pointer: what is under it when the button goes down decides whether a drag selects text or moves the page.
// Points are relative to the page area.
internal sealed class PagePointer(Viewport viewport, TextLayer text, float dpiScale, TimeSpan doubleClick)
{
    private const float ClickSlack = 4;
    private const float EdgeZone = 24;
    private const float EdgeSpeed = 0.35f;

    private enum Drag
    {
        None,
        MovePage,
        SelectText,
    }

    private Drag _drag;
    private Point _start;
    private Point _at;
    private double _startX;
    private double _startY;
    private bool _moved;
    private PageLink? _pressedLink;
    private int _clicks;
    private TimeSpan? _lastPress;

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
            return _drag == Drag.MovePage ? PointerShape.ClosedHand : PointerShape.Text;
        }

        if (text.LinkAt(at) != null)
        {
            return PointerShape.Link;
        }

        return text.IsOnText(at) ? PointerShape.Text : PointerShape.OpenHand;
    }

    public void Press(Point at, bool extend, TimeSpan time)
    {
        _clicks = _clicks < 3 && time - _lastPress <= doubleClick && IsNear(at) ? _clicks + 1 : 1;
        (_lastPress, _start, _at, _startX, _startY, _moved) = (time, at, at, viewport.X, viewport.Y, false);
        _pressedLink = extend ? null : text.LinkAt(at);
        if (extend && text.Selection != null)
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

    public void Move(Point at)
    {
        _at = at;
        _moved |= !IsNear(at);
        if (_drag == Drag.MovePage)
        {
            viewport.ScrollTo(_startX - (at.X - _start.X), _startY - (at.Y - _start.Y));
        }
        else if (_drag == Drag.SelectText && _moved)
        {
            text.ExtendSelection(at);
        }
    }

    public void ScrollAtEdge()
    {
        viewport.ScrollBy(BeyondEdge.Width * EdgeSpeed, BeyondEdge.Height * EdgeSpeed);
        text.ExtendSelection(_at);
    }

    // Returns the link that was clicked, if any.
    public PageLink? Release()
    {
        if (_drag == Drag.MovePage && !_moved)
        {
            text.Deselect();
        }

        var clicked = IsDragging && !_moved && _clicks == 1 ? _pressedLink : null;
        Cancel();
        return clicked;
    }

    public void Cancel() => (_drag, _pressedLink) = (Drag.None, null);

    private bool IsNear(Point at) => Math.Abs(at.X - _start.X) <= ClickSlack * dpiScale && Math.Abs(at.Y - _start.Y) <= ClickSlack * dpiScale;
}