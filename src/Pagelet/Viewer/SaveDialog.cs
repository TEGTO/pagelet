using Pagelet.Native;
using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Pagelet.Viewer;

internal enum SaveChoice
{
    Cancel,
    Save,
    Other,
}

// Caption is for the title bar. Save and Other are the texts of the first two buttons, with & before the letter that presses them; the third is Cancel.
internal sealed record SaveQuestion(string Caption, string Title, string Detail, string Save, string Other);

// A question in a window of its own, in the colours of the theme. The window it belongs to waits for the answer. Sizes are for 96 dpi.
internal sealed unsafe class SaveDialog : IDisposable
{
    private const int Width = 460;
    private const int Padding = 20;
    private const int IconSide = 32;
    private const int IconGap = 16;
    private const int TitleGap = 6;
    private const int StripPadding = 12;
    private const int ButtonHeight = 30;
    private const int ButtonGap = 8;
    private const int ButtonPadding = 16;
    private const int MinButton = 88;
    private const float TitleSize = 16;
    private const int WarningIcon = 32515; // OIC_WARNING

    private static readonly SaveChoice[] Choices = [SaveChoice.Save, SaveChoice.Other, SaveChoice.Cancel];

    private readonly NativeWindow _window;
    private readonly SaveQuestion _question;
    private readonly Palette _palette;
    private readonly float _dpiScale;
    private readonly TextPainter _text;
    private readonly TextPainter _title;
    private readonly Rectangle _strip;
    private readonly Rectangle _titleArea;
    private readonly Rectangle _detailArea;
    private readonly Rectangle[] _buttons;
    private int _focused;
    private int? _hovered;
    private int? _pressed;
    private SaveChoice? _answer;

    private SaveDialog(HWND owner, SaveQuestion question, Palette palette)
    {
        (_question, _palette, _dpiScale) = (question, palette, PInvoke.GetDpiForWindow(owner) / 96f);
        (_text, _title) = (new TextPainter(_dpiScale), new TextPainter(_dpiScale, TitleSize));
        int width = Scaled(Width), left = Scaled(Padding + IconSide + IconGap), inside = width - left - Scaled(Padding);
        _titleArea = new Rectangle(new Point(left, Scaled(Padding)), new Size(inside, _title.Measure(question.Title, inside).Height));
        _detailArea = new Rectangle(left, _titleArea.Bottom + Scaled(TitleGap), inside, _text.Measure(question.Detail, inside).Height);
        _strip = new Rectangle(0, _detailArea.Bottom + Scaled(Padding), width, Scaled(ButtonHeight + (2 * StripPadding)));
        _buttons = PlaceButtons(_titleArea.Right, _strip.Top + Scaled(StripPadding));
        const WINDOW_STYLE Style = WINDOW_STYLE.WS_POPUP | WINDOW_STYLE.WS_CAPTION | WINDOW_STYLE.WS_SYSMENU;
        var outer = new RECT(0, 0, width, _strip.Bottom);
        _ = PInvoke.AdjustWindowRectExForDpi(ref outer, Style, false, 0, PInvoke.GetDpiForWindow(owner));
        var size = new Size(outer.Width, outer.Height);

        _ = PInvoke.GetWindowRect(owner, out var over);
        var at = new Point(over.left + ((over.Width - size.Width) / 2), over.top + ((over.Height - size.Height) / 2));
        _window = new NativeWindow("Pagelet.Question", new WindowOptions(Style: Style, Bounds: new Rectangle(at, size), Parent: owner), OnMessage);
        _ = PInvoke.SetWindowText(_window.Handle, question.Caption);
        int dark = palette.IsDark ? 1 : 0;
        _ = PInvoke.DwmSetWindowAttribute(_window.Handle, DWMWINDOWATTRIBUTE.DWMWA_USE_IMMERSIVE_DARK_MODE, &dark, sizeof(int));
    }

    public static SaveChoice Ask(HWND owner, SaveQuestion question, bool isDark)
    {
        using var dialog = new SaveDialog(owner, question, isDark ? Palette.Dark : Palette.Light);
        return dialog.Run(owner);
    }

    public void Dispose()
    {
        _window.Dispose();
        _title.Dispose();
        _text.Dispose();
    }

    private SaveChoice Run(HWND owner)
    {
        _ = PInvoke.EnableWindow(owner, false);
        _ = PInvoke.ShowWindow(_window.Handle, SHOW_WINDOW_CMD.SW_SHOW);
        while (_answer == null)
        {
            if (PInvoke.GetMessage(out var message, default, 0, 0) <= 0)
            {
                PInvoke.PostQuitMessage((int)message.wParam.Value); // for the loop this one runs in
                break;
            }

            _ = PInvoke.TranslateMessage(message);
            _ = PInvoke.DispatchMessage(message);
        }

        _ = PInvoke.EnableWindow(owner, true); // before this window goes, or Windows would activate another program
        return _answer ?? SaveChoice.Cancel;
    }

    private nint? OnMessage(uint msg, WPARAM wParam, LPARAM lParam)
    {
        switch (msg)
        {
            case PInvoke.WM_PAINT:
                Paint();
                return 0;
            case PInvoke.WM_ERASEBKGND:
                return 1;
            case PInvoke.WM_KEYDOWN or PInvoke.WM_SYSKEYDOWN:
                return KeyDown((int)wParam.Value) ? 0 : null;
            case PInvoke.WM_MOUSEMOVE:
                Hover(ButtonAt(lParam));
                return 0;
            case PInvoke.WM_LBUTTONDOWN:
                _pressed = ButtonAt(lParam);
                _ = PInvoke.SetCapture(_window.Handle);
                return 0;
            case PInvoke.WM_LBUTTONUP:
                _ = PInvoke.ReleaseCapture();
                if (_pressed is { } pressed && ButtonAt(lParam) == pressed)
                {
                    _answer = Choices[pressed];
                }

                _pressed = null;
                return 0;
            case PInvoke.WM_CLOSE:
                _answer = SaveChoice.Cancel;
                return 0;
            default:
                return null;
        }
    }

    private bool KeyDown(int key)
    {
        const int Tab = 0x09, Enter = 0x0D, Shift = 0x10, Escape = 0x1B, Space = 0x20, Left = 0x25, Right = 0x27;
        switch (key)
        {
            case Tab when PInvoke.GetKeyState(Shift) < 0:
            case Left:
                Focus(_focused + Choices.Length - 1);
                return true;
            case Tab or Right:
                Focus(_focused + 1);
                return true;
            case Enter or Space:
                _answer = Choices[_focused];
                return true;
            case Escape:
                _answer = SaveChoice.Cancel;
                return true;
            default:
                var index = Array.FindIndex(Choices, c => LetterOf(c) == key);
                _answer = index < 0 ? null : Choices[index];
                return index >= 0;
        }
    }

    private void Focus(int button)
    {
        _focused = button % Choices.Length;
        _ = PInvoke.InvalidateRect(_window.Handle, (RECT*)null, false);
    }

    private void Hover(int? button)
    {
        if (_hovered != button)
        {
            _hovered = button;
            _ = PInvoke.InvalidateRect(_window.Handle, (RECT*)null, false);
        }
    }

    private int? ButtonAt(LPARAM lParam)
    {
        var at = new Point((short)(lParam.Value & 0xFFFF), (short)((lParam.Value >> 16) & 0xFFFF));
        var index = Array.FindIndex(_buttons, b => b.Contains(at));
        return index < 0 ? null : index;
    }

    // Side by side, the last one ending at the right.
    private Rectangle[] PlaceButtons(int right, int top)
    {
        var placed = new Rectangle[Choices.Length];
        for (var i = placed.Length - 1; i >= 0; i--)
        {
            var width = Math.Max(Scaled(MinButton), _text.Measure(LabelOf(Choices[i]), int.MaxValue).Width + (2 * Scaled(ButtonPadding)));
            placed[i] = new Rectangle(right - width, top, width, Scaled(ButtonHeight));
            right -= width + Scaled(ButtonGap);
        }

        return placed;
    }

    private string TextOf(SaveChoice choice) => choice switch
    {
        SaveChoice.Save => _question.Save,
        SaveChoice.Other => _question.Other,
        _ => "Cancel",
    };

    private string LabelOf(SaveChoice choice) => TextOf(choice).Replace("&", string.Empty, StringComparison.Ordinal);

    // Its virtual key code, or 0.
    private int LetterOf(SaveChoice choice) => TextOf(choice).IndexOf('&') is >= 0 and var mark ? char.ToUpperInvariant(TextOf(choice)[mark + 1]) : 0;

    private void Paint()
    {
        _ = PInvoke.GetClientRect(_window.Handle, out var client);
        var dc = PInvoke.BeginPaint(_window.Handle, out var paint);
        using (var frame = new DibSurface(new Size(client.Width, client.Height)))
        {
            frame.Fill(new Rectangle(Point.Empty, frame.Size), _palette.Bar);
            frame.Fill(_strip, _palette.Field);
            var icon = PInvoke.LoadImage(HINSTANCE.Null, new PCWSTR((char*)WarningIcon), GDI_IMAGE_TYPE.IMAGE_ICON, Scaled(IconSide), Scaled(IconSide), IMAGE_FLAGS.LR_SHARED);
            _ = PInvoke.DrawIconEx(frame.Dc, Scaled(Padding), Scaled(Padding), new HICON(icon.Value), Scaled(IconSide), Scaled(IconSide), 0, HBRUSH.Null, DI_FLAGS.DI_NORMAL);
            _title.DrawLines(frame.Dc, _question.Title, _titleArea, _palette.Icon);
            _text.DrawLines(frame.Dc, _question.Detail, _detailArea, _palette.Muted);
            for (var i = 0; i < _buttons.Length; i++)
            {
                DrawButton(frame, i);
            }

            _ = PInvoke.GdiFlush();
            _ = PInvoke.BitBlt(dc, 0, 0, client.Width, client.Height, frame.Dc, 0, 0, ROP_CODE.SRCCOPY);
        }

        _ = PInvoke.EndPaint(_window.Handle, paint);
    }

    private void DrawButton(DibSurface frame, int index)
    {
        var (bounds, isMain) = (_buttons[index], Choices[index] == SaveChoice.Save);
        var fill = isMain ? _palette.Accent : _palette.Bar;
        if (index == _hovered)
        {
            fill = isMain ? Strokes.Mix(_palette.Accent, _palette.Icon, 40) : _palette.Hover;
        }

        if (index == _focused)
        {
            var (ring, line) = (bounds, Math.Max(1, Scaled(1)));
            ring.Inflate(2 * line, 2 * line);
            frame.Fill(ring, _palette.Icon);
            ring.Inflate(-line, -line);
            frame.Fill(ring, _palette.Field);
        }

        frame.Fill(bounds, isMain ? fill : _palette.Line);
        var face = bounds;
        face.Inflate(-1, -1);
        frame.Fill(face, fill);
        var ink = _palette.IsDark ? _palette.Canvas : Palette.LightPaper;
        _text.Draw(frame.Dc, LabelOf(Choices[index]), bounds, isMain ? ink : _palette.Icon, DRAW_TEXT_FORMAT.DT_CENTER);
    }

    private int Scaled(int length) => (int)(length * _dpiScale);
}