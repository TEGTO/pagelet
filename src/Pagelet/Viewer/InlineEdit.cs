using Pagelet.Native;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Pagelet.Viewer;

// A Windows edit box over a field of the window. The style is one of the ES_ constants. The key handler sees each key first and returns whether it took it.
internal sealed unsafe class InlineEdit : IDisposable
{
    private const uint VkReturn = 0x0D;
    private const uint VkEscape = 0x1B;
    private const uint LastControlLetter = 0x1A;
    private const uint Backspace = 0x08;

    private readonly GCHandle _self;
    private readonly HWND _parent;
    private readonly Func<int, bool> _key;
    private readonly Action? _lostFocus;
    private readonly bool _hasLines;
    private readonly bool _isShort;
    private bool _swallowLetter;
    private HBRUSH _brush;

    public InlineEdit(HWND parent, int style, Func<int, bool> key, Action? lostFocus = null)
    {
        (_parent, _key, _lostFocus) = (parent, key, lostFocus);
        _hasLines = (style & PInvoke.ES_MULTILINE) != 0;
        _isShort = (style & PInvoke.ES_CENTER) != 0;
        _self = GCHandle.Alloc(this);
        fixed (char* name = "EDIT")
        {
            Handle = PInvoke.CreateWindowEx(0, name, null, WINDOW_STYLE.WS_CHILD | (WINDOW_STYLE)((_hasLines ? 0 : PInvoke.ES_AUTOHSCROLL) | style),
                0, 0, 0, 0, parent, HMENU.Null, HINSTANCE.Null, null);
        }

        _ = PInvoke.SetWindowSubclass(Handle, &SubclassProc, 1, (nuint)GCHandle.ToIntPtr(_self));
    }

    public HWND Handle { get; }

    public bool IsVisible { get; private set; }

    public string Text
    {
        get
        {
            var length = PInvoke.GetWindowTextLength(Handle);
            var text = new char[length + 1];
            fixed (char* start = text)
            {
                return new string(text, 0, PInvoke.GetWindowText(Handle, start, length + 1));
            }
        }
        set => PInvoke.SetWindowText(Handle, value);
    }

    private bool IsAllSelected
    {
        get
        {
            uint start, end;
            _ = PInvoke.SendMessage(Handle, PInvoke.EM_GETSEL, (nuint)(&start), (nint)(&end));
            return start == 0 && end > 0 && end == PInvoke.GetWindowTextLength(Handle);
        }
    }

    public void Place(Rectangle field, TextPainter painter)
    {
        _ = PInvoke.SendMessage(Handle, PInvoke.WM_SETFONT, new WPARAM((nuint)painter.Font.Value), 0);
        var height = Math.Min(field.Height, painter.LineHeight);
        _ = PInvoke.SetWindowPos(Handle, HWND.Null, field.X, field.Y + ((field.Height - height) / 2), field.Width, height, SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
    }

    // For one with several lines, which start at the top.
    public void Fill(Rectangle field, TextPainter painter)
    {
        _ = PInvoke.SendMessage(Handle, PInvoke.WM_SETFONT, new WPARAM((nuint)painter.Font.Value), 0);
        _ = PInvoke.SetWindowPos(Handle, HWND.Null, field.X, field.Y, Math.Max(0, field.Width), Math.Max(0, field.Height), SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
    }

    public void MoveToEnd() => PInvoke.SendMessage(Handle, PInvoke.EM_SETSEL, int.MaxValue, int.MaxValue);

    public void Show()
    {
        IsVisible = true;
        _ = PInvoke.ShowWindow(Handle, SHOW_WINDOW_CMD.SW_SHOW);
        _ = PInvoke.SetFocus(Handle);
        _ = PInvoke.SendMessage(Handle, PInvoke.EM_SETSEL, 0, -1);
    }

    public void Hide()
    {
        if (!IsVisible)
        {
            return;
        }

        IsVisible = false; // first: hiding takes the focus away, which can lead back here
        var hadFocus = PInvoke.GetFocus() == Handle;
        _ = PInvoke.ShowWindow(Handle, SHOW_WINDOW_CMD.SW_HIDE);
        if (hadFocus)
        {
            _ = PInvoke.SetFocus(_parent);
        }
    }

    // Answers WM_CTLCOLOREDIT.
    public nint Colors(HDC dc, Palette palette)
    {
        _ = PInvoke.SetTextColor(dc, TextPainter.ColorRef(palette.Icon));
        _ = PInvoke.SetBkColor(dc, TextPainter.ColorRef(palette.Field));
        _ = PInvoke.DeleteObject(new HGDIOBJ(_brush.Value));
        _brush = PInvoke.CreateSolidBrush(TextPainter.ColorRef(palette.Field));
        return (nint)_brush.Value;
    }

    public void Dispose()
    {
        _ = PInvoke.RemoveWindowSubclass(Handle, &SubclassProc, 1);
        _ = PInvoke.DestroyWindow(Handle);
        _ = PInvoke.DeleteObject(new HGDIOBJ(_brush.Value));
        _self.Free();
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT SubclassProc(HWND window, uint msg, WPARAM wParam, LPARAM lParam, nuint id, nuint data)
    {
        var self = (InlineEdit)GCHandle.FromIntPtr((nint)data).Target!;
        switch (msg)
        {
            case PInvoke.WM_KEYDOWN:
                self._swallowLetter = self._key((int)wParam.Value);
                if (self._swallowLetter)
                {
                    return default;
                }

                break;
            // The edit box beeps at letters it has no use for, such as the one Ctrl+F makes.
            case PInvoke.WM_CHAR when wParam.Value is VkEscape || (wParam.Value == VkReturn && !self._hasLines) || (self._swallowLetter && wParam.Value is <= LastControlLetter and not Backspace):
                return default;
            // A double click on the field opens the box and then lands in it: what is typed next would go into the old number instead of replacing it.
            case PInvoke.WM_LBUTTONDOWN when self._isShort && self.IsAllSelected:
                return default;
            case PInvoke.WM_KILLFOCUS:
                self._lostFocus?.Invoke();
                break;
            default:
                break;
        }

        return PInvoke.DefSubclassProc(window, msg, wParam, lParam);
    }
}