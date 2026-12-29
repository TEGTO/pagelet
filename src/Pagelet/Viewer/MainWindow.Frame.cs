using Pagelet.Settings;
using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Pagelet.Viewer;

// The window without Windows' own title bar: the tabs take its place. Also full screen.
internal sealed unsafe partial class MainWindow
{
    private const int TopResizeZone = 4;
    // At 96 dpi. Any smaller, and the toolbar loses most of its buttons and the options do not fit.
    private const int MinWidth = 640;
    private const int MinHeight = 480;

    private bool _isFullScreen;
    private WINDOW_STYLE _styleBefore;
    private WINDOWPLACEMENT _placementBefore;
    private ViewCommand? _pressedButton;
    private bool _isMouseInFrame;

    private bool IsMaximized => PInvoke.IsZoomed(Handle);

    // In full screen the one it returns to.
    private WindowPlace Place
    {
        get
        {
            var placement = _isFullScreen ? _placementBefore : Placement();
            var normal = placement.rcNormalPosition;
            var isMaximized = placement.showCmd == SHOW_WINDOW_CMD.SW_SHOWMAXIMIZED || (placement.showCmd == SHOW_WINDOW_CMD.SW_SHOWMINIMIZED && placement.flags.HasFlag(WINDOWPLACEMENT_FLAGS.WPF_RESTORETOMAXIMIZED));
            return new WindowPlace(normal.left, normal.top, normal.Width, normal.Height, isMaximized);
        }
    }

    public void BringToFront()
    {
        if (PInvoke.IsIconic(Handle))
        {
            _ = PInvoke.ShowWindow(Handle, SHOW_WINDOW_CMD.SW_RESTORE);
        }

        _ = PInvoke.SetForegroundWindow(Handle);
    }

    private nint? OnFrameMessage(uint msg, WPARAM wParam, LPARAM lParam) => msg switch
    {
        PInvoke.WM_NCCALCSIZE when wParam.Value != 0 => CalculateClient(wParam, lParam),
        PInvoke.WM_GETMINMAXINFO => Done(() => ((MINMAXINFO*)lParam.Value)->ptMinTrackSize = new Point((int)(MinWidth * _dpiScale), (int)(MinHeight * _dpiScale))),
        PInvoke.WM_NCHITTEST => HitTest(lParam),
        PInvoke.WM_NCMOUSEMOVE => MouseMoveInFrame(ScreenPoint(lParam)),
        PInvoke.WM_NCMOUSELEAVE => Done(() => MouseLeave(fromFrame: true)),
        // Windows would draw its own old-style buttons over ours while they are held.
        PInvoke.WM_NCLBUTTONDOWN or PInvoke.WM_NCLBUTTONDBLCLK when ButtonFor(wParam) is { } button => Done(() => _pressedButton = button),
        PInvoke.WM_NCLBUTTONUP when ButtonFor(wParam) is { } button => Done(() =>
        {
            if (button == _pressedButton)
            {
                Run(button);
            }

            _pressedButton = null;
        }),
        _ => null,
    };

    // Everything but the top edge stays as Windows wants it, which keeps its shadow, borders and resizing.
    private nint CalculateClient(WPARAM wParam, LPARAM lParam)
    {
        if (_isFullScreen)
        {
            return 0;
        }

        ref var client = ref ((NCCALCSIZE_PARAMS*)lParam.Value)->rgrc.AsSpan()[0];
        var top = client.top;
        var result = PInvoke.DefWindowProc(Handle, PInvoke.WM_NCCALCSIZE, wParam, lParam);
        // A maximized window reaches past the edges of the screen by the width of its frame.
        client.top = IsMaximized ? top + FrameThickness : top;
        return result.Value;
    }

    private int FrameThickness
    {
        get
        {
            var dpi = PInvoke.GetDpiForWindow(Handle);
            return PInvoke.GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CYSIZEFRAME, dpi) + PInvoke.GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CXPADDEDBORDER, dpi);
        }
    }

    private nint HitTest(LPARAM lParam)
    {
        var hit = PInvoke.DefWindowProc(Handle, PInvoke.WM_NCHITTEST, 0, lParam).Value;
        var at = ScreenPoint(lParam);
        if (hit != PInvoke.HTCLIENT || at.Y >= TabsHeight)
        {
            return hit;
        }

        var zone = (int)(TopResizeZone * _dpiScale);
        if (!IsMaximized && at.Y < zone)
        {
            var right = at.X >= ClientSize.Width - zone ? PInvoke.HTTOPRIGHT : PInvoke.HTTOP;
            return (nint)(at.X < zone ? PInvoke.HTTOPLEFT : right);
        }

        return (nint)(CommandAt(at) switch
        {
            ViewCommand.Minimize => PInvoke.HTMINBUTTON,
            ViewCommand.Maximize or ViewCommand.Restore => PInvoke.HTMAXBUTTON, // Windows 11 shows its window layouts there
            ViewCommand.CloseWindow => PInvoke.HTCLOSE,
            null when TabAt(at) == null => PInvoke.HTCAPTION,
            _ => PInvoke.HTCLIENT,
        });
    }

    private ViewCommand? ButtonFor(WPARAM hit) => (uint)hit.Value switch
    {
        PInvoke.HTMINBUTTON => ViewCommand.Minimize,
        PInvoke.HTMAXBUTTON => IsMaximized ? ViewCommand.Restore : ViewCommand.Maximize,
        PInvoke.HTCLOSE => ViewCommand.CloseWindow,
        _ => null,
    };

    private nint? MouseMoveInFrame(Point at)
    {
        TrackMouse(at, inFrame: true);
        if (UpdateHover())
        {
            Redraw();
        }

        return null;
    }

    // Windows reports leaving the title bar and leaving the rest of the window separately, and each must be asked for.
    private void TrackMouse(Point at, bool inFrame)
    {
        if (_mouse == null || _isMouseInFrame != inFrame)
        {
            var track = new TRACKMOUSEEVENT
            {
                cbSize = (uint)sizeof(TRACKMOUSEEVENT),
                dwFlags = TRACKMOUSEEVENT_FLAGS.TME_LEAVE | (inFrame ? TRACKMOUSEEVENT_FLAGS.TME_NONCLIENT : 0),
                hwndTrack = Handle,
            };
            _ = PInvoke.TrackMouseEvent(ref track);
        }

        (_mouse, _isMouseInFrame) = (at, inFrame);
    }

    // The message can come after the mouse was already seen in the other part.
    private void MouseLeave(bool fromFrame)
    {
        if (fromFrame != _isMouseInFrame)
        {
            return;
        }

        _mouse = null;
        if (UpdateHover())
        {
            Redraw();
        }
    }

    private void SystemCommand(uint command) => PInvoke.PostMessage(Handle, PInvoke.WM_SYSCOMMAND, command, 0);

    private void ToggleFullScreen()
    {
        const SET_WINDOW_POS_FLAGS FrameChanged = SET_WINDOW_POS_FLAGS.SWP_FRAMECHANGED | SET_WINDOW_POS_FLAGS.SWP_NOOWNERZORDER | SET_WINDOW_POS_FLAGS.SWP_NOZORDER;
        _isFullScreen = !_isFullScreen;
        if (_isFullScreen)
        {
            _styleBefore = (WINDOW_STYLE)PInvoke.GetWindowLongPtr(Handle, WINDOW_LONG_PTR_INDEX.GWL_STYLE);
            _placementBefore = Placement();

            var screen = Monitor().rcMonitor;
            _ = PInvoke.SetWindowLongPtr(Handle, WINDOW_LONG_PTR_INDEX.GWL_STYLE, (nint)(_styleBefore & ~WINDOW_STYLE.WS_OVERLAPPEDWINDOW));
            _ = PInvoke.SetWindowPos(Handle, HWND.Null, screen.left, screen.top, screen.Width, screen.Height, FrameChanged);
        }
        else
        {
            _ = PInvoke.SetWindowLongPtr(Handle, WINDOW_LONG_PTR_INDEX.GWL_STYLE, (nint)_styleBefore);
            fixed (WINDOWPLACEMENT* placement = &_placementBefore)
            {
                _ = PInvoke.SetWindowPlacement(Handle, placement);
            }

            _ = PInvoke.SetWindowPos(Handle, HWND.Null, 0, 0, 0, 0, FrameChanged | SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE);
        }

        Resize();
    }

    private WINDOWPLACEMENT Placement()
    {
        var placement = new WINDOWPLACEMENT { length = (uint)sizeof(WINDOWPLACEMENT) };
        _ = PInvoke.GetWindowPlacement(Handle, &placement);
        return placement;
    }

    // Windows itself brings back a place that is no longer on any screen.
    private void RestorePlace(WindowPlace place)
    {
        var placement = new WINDOWPLACEMENT
        {
            length = (uint)sizeof(WINDOWPLACEMENT),
            showCmd = SHOW_WINDOW_CMD.SW_HIDE,
            rcNormalPosition = new RECT(place.X, place.Y, place.X + place.Width, place.Y + place.Height),
        };
        // Twice, because arriving on a screen with another scale changes the size.
        _ = PInvoke.SetWindowPlacement(Handle, &placement);
        _ = PInvoke.SetWindowPlacement(Handle, &placement);
    }

    private MONITORINFO Monitor()
    {
        var info = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        _ = PInvoke.GetMonitorInfo(PInvoke.MonitorFromWindow(Handle, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST), &info);
        return info;
    }
}