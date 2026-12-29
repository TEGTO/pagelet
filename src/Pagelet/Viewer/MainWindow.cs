using System.Drawing;
using System.Globalization;
using Pagelet.Document;
using Pagelet.Native;
using Pagelet.Settings;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Pagelet.Viewer;

internal sealed unsafe class MainWindow : IDisposable
{
    private const uint WmDocumentReady = PInvoke.WM_APP;
    private const int VkShift = 0x10;
    private const int VkControl = 0x11;
    private const int MkShift = 0x4;
    private const int MkControl = 0x8;
    private const int WheelNotch = 120;
    private const float WheelStep = 110;
    private const float LineStep = 48;
    private const float ZoomStep = 1.2f;
    private const float ScreenOverlap = 0.1f;

    private enum Drag
    {
        None,
        Page,
        VerticalThumb,
        HorizontalThumb,
    }

    private readonly NativeWindow _window;
    private readonly Action<AppSettings> _saveSettings;
    private AppSettings _settings;
    private DocumentView? _view;
    private Palette _palette;
    private float _dpiScale;
    private TextPainter _text;
    private DibSurface? _frame;
    private InlineEdit? _edit;
    private BarToolTips? _tips;
    private ViewCommand? _hovered;
    private Drag _drag;
    private Point _dragStart;
    private double _dragX;
    private double _dragY;

    public MainWindow(AppSettings settings, Action<AppSettings> saveSettings)
    {
        _settings = settings;
        _saveSettings = saveSettings;
        _palette = Palette.For(settings.Theme);
        var bounds = new Rectangle(PInvoke.CW_USEDEFAULT, PInvoke.CW_USEDEFAULT, 1000, 1000);
        _window = new NativeWindow("Pagelet.Main", new WindowOptions(Style: WINDOW_STYLE.WS_OVERLAPPEDWINDOW | WINDOW_STYLE.WS_CLIPCHILDREN, Bounds: bounds), OnMessage);
        _dpiScale = PInvoke.GetDpiForWindow(Handle) / 96f;
        _text = new TextPainter(_dpiScale);
        PInvoke.SetWindowText(Handle, "Pagelet");
        PInvoke.DragAcceptFiles(Handle, true);
        FitToMonitor();
        ApplyTheme();
    }

    public HWND Handle => _window.Handle;

    // For tests: what is on screen and where.
    public DocumentView? View => _view;

    public void Show() => PInvoke.ShowWindow(Handle, SHOW_WINDOW_CMD.SW_SHOWNORMAL);

    public void Open(string path) => Open(path, new DocumentWorker(path));

    // The worker may have been started before this window existed, to have the first page sooner.
    public void Open(string path, DocumentWorker worker)
    {
        _view?.Dispose();
        _view = new DocumentView(worker, path);
        _view.Viewport.Resize(PageArea().Size, PixelsPerPoint);
        PInvoke.SetWindowText(Handle, $"{Path.GetFileName(path)} - Pagelet");
        worker.NotifyWith(() => PInvoke.PostMessage(Handle, WmDocumentReady, 0, 0));
        Redraw();
    }

    public void Dispose()
    {
        _tips?.Dispose();
        _edit?.Dispose();
        _view?.Dispose();
        _window.Dispose();
        _frame?.Dispose();
        _text.Dispose();
    }

    private float PixelsPerPoint => _dpiScale * 96 / 72;

    private int BarHeight => TopBar.Height(_dpiScale);

    private nint? OnMessage(uint msg, WPARAM wParam, LPARAM lParam) => msg switch
    {
        PInvoke.WM_PAINT => Done(Paint),
        PInvoke.WM_ERASEBKGND => 1, // Paint covers everything; erasing first would flicker
        PInvoke.WM_SIZE => Done(Resize),
        WmDocumentReady => Done(() =>
        {
            _view?.Collect();
            Redraw();
        }),
        PInvoke.WM_KEYDOWN => KeyDown((int)wParam.Value),
        PInvoke.WM_MOUSEWHEEL => Done(() => Wheel((short)(wParam.Value >> 16), ScreenPoint(lParam), (int)wParam.Value, horizontal: false)),
        PInvoke.WM_MOUSEHWHEEL => Done(() => Wheel(-(short)(wParam.Value >> 16), ScreenPoint(lParam), (int)wParam.Value, horizontal: true)),
        PInvoke.WM_LBUTTONDOWN => Done(() => MouseDown(ClientPoint(lParam))),
        PInvoke.WM_MOUSEMOVE => Done(() => MouseMove(ClientPoint(lParam))),
        PInvoke.WM_MOUSELEAVE => Done(() => Hover(null)),
        PInvoke.WM_LBUTTONUP => Done(() => PInvoke.ReleaseCapture()),
        PInvoke.WM_CAPTURECHANGED => Done(() => _drag = Drag.None),
        PInvoke.WM_DROPFILES => Done(() => Drop(new HDROP((void*)wParam.Value))),
        PInvoke.WM_CTLCOLOREDIT => _edit?.Colors(new HDC((void*)wParam.Value), _palette),
        PInvoke.WM_SETTINGCHANGE => Done(ApplyTheme),
        PInvoke.WM_DPICHANGED => Done(() => DpiChanged((int)(wParam.Value & 0xFFFF), *(RECT*)lParam.Value)),
        PInvoke.WM_DESTROY => Done(() => PInvoke.PostQuitMessage(0)),
        _ => null,
    };

    private static nint Done(Action action)
    {
        action();
        return 0;
    }

    private void Run(ViewCommand command)
    {
        switch (command)
        {
            case ViewCommand.Open:
                if (OpenDialog.AskForPdf(Handle) is { } path)
                {
                    Open(path);
                }

                return;
            case ViewCommand.DarkPages:
                _settings = _settings with { DarkPages = !_settings.DarkPages };
                _saveSettings(_settings);
                break;
            default:
                if (_view is { Viewport.IsEmpty: false } view)
                {
                    Run(command, view);
                }

                break;
        }

        Redraw();
    }

    private void Run(ViewCommand command, DocumentView view)
    {
        var viewport = view.Viewport;
        var center = new Point(viewport.Size.Width / 2, viewport.Size.Height / 2);
        switch (command)
        {
            case ViewCommand.EditPage:
                Edit(command, (viewport.CurrentPage + 1).ToString(CultureInfo.InvariantCulture), text =>
                {
                    if (view.FindPage(text) is { } page)
                    {
                        viewport.GoTo(page);
                    }
                });
                break;
            case ViewCommand.EditZoom:
                Edit(command, ZoomText(viewport), text =>
                {
                    if (ParseZoom(text) is { } factor)
                    {
                        viewport.SetZoom(Zoom.Custom(factor));
                    }
                });
                break;
            case ViewCommand.ZoomIn:
                viewport.ZoomBy(ZoomStep, center);
                break;
            case ViewCommand.ZoomOut:
                viewport.ZoomBy(1 / ZoomStep, center);
                break;
            case ViewCommand.FitWidth:
                viewport.SetZoom(new Zoom(ZoomMode.FitWidth));
                break;
            case ViewCommand.FitPage:
                var current = viewport.CurrentPage;
                viewport.SetZoom(new Zoom(ZoomMode.FitPage));
                viewport.GoTo(current);
                break;
            case ViewCommand.ActualSize:
                viewport.SetZoom(Zoom.Custom(1));
                break;
            case ViewCommand.RotateLeft:
                viewport.Rotate(-90);
                break;
            case ViewCommand.RotateRight:
                viewport.Rotate(90);
                break;
            case ViewCommand.PageUp:
                PageStep(viewport, -1);
                break;
            case ViewCommand.PageDown:
                PageStep(viewport, 1);
                break;
            case ViewCommand.LineUp:
                viewport.ScrollBy(0, -LineStep * _dpiScale);
                break;
            case ViewCommand.LineDown:
                viewport.ScrollBy(0, LineStep * _dpiScale);
                break;
            case ViewCommand.ScrollLeft:
                viewport.ScrollBy(-LineStep * _dpiScale, 0);
                break;
            case ViewCommand.ScrollRight:
                viewport.ScrollBy(LineStep * _dpiScale, 0);
                break;
            case ViewCommand.Start:
                viewport.ScrollTo(viewport.X, 0);
                break;
            case ViewCommand.End:
                viewport.ScrollTo(viewport.X, viewport.Layout.Height);
                break;
        }
    }

    private static void PageStep(Viewport viewport, int direction)
    {
        if (viewport.Zoom.Mode == ZoomMode.FitPage)
        {
            viewport.GoTo(viewport.CurrentPage + direction);
        }
        else
        {
            viewport.ScrollBy(0, direction * viewport.Size.Height * (1 - ScreenOverlap));
        }
    }

    internal static float? ParseZoom(string text) =>
        float.TryParse(text.Trim().TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out var percent) && percent > 0 ? percent / 100 : null;

    private static string ZoomText(Viewport viewport) => string.Create(CultureInfo.InvariantCulture, $"{viewport.CurrentFactor * 100:F0}%");

    private void Edit(ViewCommand field, string text, Action<string> accept)
    {
        _edit ??= new InlineEdit(Handle);
        var bounds = TopBar.Items(_dpiScale).First(i => i.Command == field).Bounds;
        _edit.Show(bounds, text, _text, typed =>
        {
            accept(typed);
            Redraw();
        });
    }

    private nint? KeyDown(int key)
    {
        if (KeyMap.Find(key, IsDown(VkControl), IsDown(VkShift)) is not { } command)
        {
            return null;
        }

        Run(command);
        return 0;
    }

    // The keys come with the message: a touchpad pinch reports Ctrl only there.
    private void Wheel(int delta, Point at, int keys, bool horizontal)
    {
        if (_view is not { } view)
        {
            return;
        }

        if ((keys & MkControl) != 0)
        {
            view.Viewport.ZoomBy(MathF.Pow(ZoomStep, delta / (float)WheelNotch), new Point(at.X, Math.Max(0, at.Y - BarHeight)));
        }
        else
        {
            var distance = -delta * WheelStep * _dpiScale / WheelNotch;
            var sideways = horizontal || (keys & MkShift) != 0;
            view.Viewport.ScrollBy(sideways ? distance : 0, sideways ? 0 : distance);
        }

        Redraw();
    }

    private void MouseDown(Point at)
    {
        PInvoke.SetFocus(Handle);
        if (at.Y < BarHeight)
        {
            if (TopBar.HitTest(at, _dpiScale) is { } command)
            {
                Run(command);
            }

            return;
        }

        if (_view is not { Viewport.IsEmpty: false } view)
        {
            if (_view == null)
            {
                Run(ViewCommand.Open);
            }

            return;
        }

        (_dragStart, _dragX, _dragY) = (at, view.Viewport.X, view.Viewport.Y);
        _drag = Drag.Page;
        if (VerticalBar(view.Viewport) is { Needed: true } vertical && at.X >= PageArea().Right - ThumbArea)
        {
            _drag = Drag.VerticalThumb;
            JumpToThumb(vertical, at.Y - BarHeight, y => view.Viewport.ScrollTo(view.Viewport.X, y));
            _dragY = VerticalBar(view.Viewport).ThumbStart;
        }
        else if (HorizontalBar(view.Viewport) is { Needed: true } horizontal && at.Y >= PageArea().Bottom - ThumbArea)
        {
            _drag = Drag.HorizontalThumb;
            JumpToThumb(horizontal, at.X, x => view.Viewport.ScrollTo(x, view.Viewport.Y));
            _dragX = HorizontalBar(view.Viewport).ThumbStart;
        }

        PInvoke.SetCapture(Handle);
        Redraw();
    }

    // A press beside the thumb brings its middle there first.
    private static void JumpToThumb(ScrollBar bar, int at, Action<double> scrollTo)
    {
        if (at < bar.ThumbStart || at > bar.ThumbStart + bar.ThumbLength)
        {
            scrollTo(bar.PositionFor(at - (bar.ThumbLength / 2)));
        }
    }

    private void MouseMove(Point at)
    {
        if (_view is { } view && _drag != Drag.None)
        {
            var viewport = view.Viewport;
            int dx = at.X - _dragStart.X, dy = at.Y - _dragStart.Y;
            switch (_drag)
            {
                case Drag.Page:
                    viewport.ScrollTo(_dragX - dx, _dragY - dy);
                    break;
                case Drag.VerticalThumb:
                    viewport.ScrollTo(viewport.X, VerticalBar(viewport).PositionFor((int)_dragY + dy));
                    break;
                case Drag.HorizontalThumb:
                    viewport.ScrollTo(HorizontalBar(viewport).PositionFor((int)_dragX + dx), viewport.Y);
                    break;
            }

            Redraw();
            return;
        }

        if (_tips == null && at.Y < BarHeight)
        {
            _tips = new BarToolTips(Handle);
            _tips.Update(_dpiScale);
        }

        Hover(TopBar.HitTest(at, _dpiScale));
    }

    private void Hover(ViewCommand? command)
    {
        if (command == _hovered)
        {
            return;
        }

        _hovered = command;
        if (command != null)
        {
            var track = new Windows.Win32.UI.Input.KeyboardAndMouse.TRACKMOUSEEVENT
            {
                cbSize = (uint)sizeof(Windows.Win32.UI.Input.KeyboardAndMouse.TRACKMOUSEEVENT),
                dwFlags = Windows.Win32.UI.Input.KeyboardAndMouse.TRACKMOUSEEVENT_FLAGS.TME_LEAVE,
                hwndTrack = Handle,
            };
            PInvoke.TrackMouseEvent(ref track);
        }

        Redraw();
    }

    private void Drop(HDROP files)
    {
        var length = PInvoke.DragQueryFile(files, 0, null, 0);
        var buffer = new char[length + 1];
        fixed (char* start = buffer)
        {
            _ = PInvoke.DragQueryFile(files, 0, start, length + 1);
        }

        PInvoke.DragFinish(files);
        Open(new string(buffer, 0, (int)length));
    }

    private void Resize()
    {
        _view?.Viewport.Resize(PageArea().Size, PixelsPerPoint);
        Redraw();
    }

    private void DpiChanged(int dpi, RECT suggested)
    {
        _dpiScale = dpi / 96f;
        _text.Dispose();
        _text = new TextPainter(_dpiScale);
        _tips?.Update(_dpiScale);
        PInvoke.SetWindowPos(Handle, HWND.Null, suggested.left, suggested.top, suggested.Width, suggested.Height,
            SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
        Resize();
    }

    // Tall enough for a page where the monitor allows it.
    private void FitToMonitor()
    {
        var info = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        PInvoke.GetMonitorInfo(PInvoke.MonitorFromWindow(Handle, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST), &info);
        PInvoke.GetWindowRect(Handle, out var window);
        var width = Math.Min((int)(1000 * _dpiScale), info.rcWork.Width);
        var height = Math.Min((int)(1200 * _dpiScale), info.rcWork.Height);
        PInvoke.SetWindowPos(Handle, HWND.Null, Math.Clamp(window.left, info.rcWork.left, info.rcWork.right - width),
            Math.Clamp(window.top, info.rcWork.top, info.rcWork.bottom - height), width, height,
            SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
    }

    private void ApplyTheme()
    {
        _palette = Palette.For(_settings.Theme);
        // The caption colour is ignored before Windows 11; the dark flag still gives Windows 10 a dark title bar.
        int dark = _palette.IsDark ? 1 : 0;
        var caption = TextPainter.ColorRef(_palette.Bar);
        PInvoke.DwmSetWindowAttribute(Handle, DWMWINDOWATTRIBUTE.DWMWA_USE_IMMERSIVE_DARK_MODE, &dark, sizeof(int));
        PInvoke.DwmSetWindowAttribute(Handle, DWMWINDOWATTRIBUTE.DWMWA_CAPTION_COLOR, &caption, (uint)sizeof(COLORREF));
        Redraw();
    }

    private void Redraw() => PInvoke.InvalidateRect(Handle, (RECT*)null, false);

    private void Paint()
    {
        PInvoke.GetClientRect(Handle, out var client);
        var size = new Size(client.Width, client.Height);
        var dc = PInvoke.BeginPaint(Handle, out var paint);
        if (size.Width > 0 && size.Height > 0)
        {
            if (_frame?.Size != size)
            {
                _frame?.Dispose();
                _frame = new DibSurface(size);
            }

            Compose(_frame);
            PInvoke.BitBlt(dc, 0, 0, size.Width, size.Height, _frame.Dc, 0, 0, ROP_CODE.SRCCOPY);
        }

        PInvoke.EndPaint(Handle, paint);
    }

    private void Compose(DibSurface frame)
    {
        var area = PageArea();
        if (_view is { } view)
        {
            view.Collect(); // before drawing, or a finished tile would be asked for again
            view.Draw(frame, area, _palette, _settings.DarkPages, _text);
            DrawScrollBars(frame, area, view.Viewport);
            if (view.Error != null)
            {
                _text.Draw(frame.Dc, $"This file can't be opened: {view.Error}", area, _palette.Muted, DRAW_TEXT_FORMAT.DT_CENTER);
            }
        }
        else
        {
            frame.Fill(area, _palette.Canvas);
            _text.Draw(frame.Dc, "Click to open a PDF, or drop one here", area, _palette.Muted, DRAW_TEXT_FORMAT.DT_CENTER);
        }

        var viewport = _view?.Viewport;
        var zoom = viewport is { IsEmpty: false } ? ZoomText(viewport) : string.Empty;
        TopBar.Draw(frame, _dpiScale, _palette, new TopBarState(_view?.PageText ?? string.Empty, zoom, viewport?.Zoom.Mode ?? ZoomMode.Custom, _settings.DarkPages, _hovered), _text);
        PInvoke.GdiFlush();
    }

    private void DrawScrollBars(DibSurface frame, Rectangle area, Viewport viewport)
    {
        int thickness = (int)(6 * _dpiScale), inset = (int)(3 * _dpiScale);
        if (VerticalBar(viewport) is { Needed: true } vertical)
        {
            frame.Fill(new Rectangle(area.Right - inset - thickness, area.Top + vertical.ThumbStart, thickness, vertical.ThumbLength),
                _drag == Drag.VerticalThumb ? Palette.Accent : _palette.Thumb);
        }

        if (HorizontalBar(viewport) is { Needed: true } horizontal)
        {
            frame.Fill(new Rectangle(area.Left + horizontal.ThumbStart, area.Bottom - inset - thickness, horizontal.ThumbLength, thickness),
                _drag == Drag.HorizontalThumb ? Palette.Accent : _palette.Thumb);
        }
    }

    // Wider than the drawn thumb, so it is easy to hit.
    private int ThumbArea => (int)(14 * _dpiScale);

    private int MinThumb => (int)(32 * _dpiScale);

    private ScrollBar VerticalBar(Viewport viewport) =>
        new(viewport.Size.Height, viewport.Size.Height, viewport.IsEmpty ? 0 : viewport.Layout.Height, viewport.Y, MinThumb);

    private ScrollBar HorizontalBar(Viewport viewport) => new(viewport.Size.Width, viewport.Size.Width, viewport.Layout.Width, viewport.X, MinThumb);

    private Rectangle PageArea()
    {
        PInvoke.GetClientRect(Handle, out var client);
        return Rectangle.FromLTRB(0, Math.Min(BarHeight, client.Height), client.Width, client.Height);
    }

    private static Point ClientPoint(LPARAM lParam) => new((short)(lParam.Value & 0xFFFF), (short)((lParam.Value >> 16) & 0xFFFF));

    private Point ScreenPoint(LPARAM lParam)
    {
        var point = ClientPoint(lParam);
        PInvoke.ScreenToClient(Handle, &point);
        return point;
    }

    private static bool IsDown(int key) => PInvoke.GetKeyState(key) < 0;
}