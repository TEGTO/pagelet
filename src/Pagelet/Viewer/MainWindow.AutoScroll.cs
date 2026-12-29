using Pagelet.Native;
using System.Drawing;
using Windows.Win32;

namespace Pagelet.Viewer;

// The middle button: the pages move on their own, faster the further the mouse is from where it was pressed.
// A click keeps them moving until the next one; holding the button ends it on release.
internal sealed partial class MainWindow
{
    private const float Rest = 12;
    private const float Speed = 0.9f;
    private const int MarkSide = 30;
    private static readonly TimeSpan LongestStep = TimeSpan.FromMilliseconds(50);

    private Point? _autoScrollFrom;
    private TimeSpan _autoScrolledAt;

    // Pixels per second.
    private SizeF AutoScrollSpeed
    {
        get
        {
            return _autoScrollFrom is { } from && _mouse is { } at ? new SizeF(Along(at.X - from.X), Along(at.Y - from.Y)) : SizeF.Empty;

            float Along(int distance)
            {
                var beyond = Math.Max(0, (Math.Abs(distance) / _dpiScale) - Rest);
                return Math.Sign(distance) * MathF.Pow(beyond, 1.5f) * Speed * _dpiScale;
            }
        }
    }

    private void MiddleDown(Point at)
    {
        if (TabAt(at) is { } tab)
        {
            CloseTab(tab);
        }
        else if (!EndAutoScroll() && _view is { Viewport.IsEmpty: false } view && PageArea().Contains(at) && _drag == Drag.None && _pointer is { IsDragging: false })
        {
            view.Viewport.Stop();
            (_autoScrollFrom, _mouse) = (at, at);
            _ = PInvoke.SetCapture(Handle);
            _ = UpdateHover();
            Redraw();
        }
    }

    private void MiddleUp()
    {
        if (!AutoScrollSpeed.IsEmpty)
        {
            _ = EndAutoScroll();
        }
    }

    // True if there was something to end.
    private bool EndAutoScroll()
    {
        if (_autoScrollFrom == null)
        {
            return false;
        }

        _autoScrollFrom = null;
        _ = PInvoke.ReleaseCapture();
        Redraw();
        return true;
    }

    private void AutoScroll(Viewport viewport)
    {
        var (speed, now) = (AutoScrollSpeed, Now);
        var time = (float)Math.Min((now - _autoScrolledAt).TotalSeconds, LongestStep.TotalSeconds);
        _autoScrolledAt = now;
        if (!speed.IsEmpty)
        {
            viewport.ScrollBy(speed.Width * time, speed.Height * time, turnAfter: viewport.Size.Height / 2.0);
        }
    }

    private void DrawAutoScroll(DibSurface frame, Rectangle area)
    {
        if (_autoScrollFrom is not { } from)
        {
            return;
        }

        var side = (int)(MarkSide * _dpiScale);
        var mark = new Rectangle(from.X - (side / 2), from.Y - (side / 2), side, side);
        frame.Fill(Rectangle.Intersect(mark, area), _palette.Thumb);
        mark.Inflate(-1, -1);
        frame.Fill(Rectangle.Intersect(mark, area), _palette.Bar);
        var half = mark with { Height = mark.Height / 2 };
        Icons.Draw(ViewCommand.PreviousPage, frame.Pixels(), frame.Size.Width, area, half, _dpiScale * 0.7f, _palette.Icon);
        Icons.Draw(ViewCommand.NextPage, frame.Pixels(), frame.Size.Width, area, half with { Y = half.Bottom }, _dpiScale * 0.7f, _palette.Icon);
    }
}