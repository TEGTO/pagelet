using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Pagelet.Native;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Pagelet.Viewer;

// A Windows edit box shown over a top bar field while typing: Enter accepts, Esc or a click elsewhere gives up.
internal sealed unsafe class InlineEdit : IDisposable
{
    private const uint VkReturn = 0x0D;
    private const uint VkEscape = 0x1B;

    private readonly GCHandle _self;
    private readonly HWND _parent;
    private Action<string>? _accept;
    private HBRUSH _brush;

    public InlineEdit(HWND parent)
    {
        _parent = parent;
        _self = GCHandle.Alloc(this);
        fixed (char* name = "EDIT")
        {
            Handle = PInvoke.CreateWindowEx(0, name, null, WINDOW_STYLE.WS_CHILD | (WINDOW_STYLE)(PInvoke.ES_CENTER | PInvoke.ES_AUTOHSCROLL),
                0, 0, 0, 0, parent, HMENU.Null, HINSTANCE.Null, null);
        }

        PInvoke.SetWindowSubclass(Handle, &SubclassProc, 1, (nuint)GCHandle.ToIntPtr(_self));
    }

    public HWND Handle { get; }

    public void Show(Rectangle field, string text, TextPainter painter, Action<string> accept)
    {
        _accept = accept;
        PInvoke.SendMessage(Handle, PInvoke.WM_SETFONT, new WPARAM((nuint)painter.Font.Value), 0);
        PInvoke.SetWindowText(Handle, text);
        var height = Math.Min(field.Height, painter.LineHeight);
        PInvoke.SetWindowPos(Handle, HWND.Null, field.X, field.Y + ((field.Height - height) / 2), field.Width, height,
            SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_SHOWWINDOW);
        PInvoke.SetFocus(Handle);
        PInvoke.SendMessage(Handle, PInvoke.EM_SETSEL, 0, -1);
    }

    // Answers WM_CTLCOLOREDIT.
    public nint Colors(HDC dc, Palette palette)
    {
        PInvoke.SetTextColor(dc, TextPainter.ColorRef(palette.Icon));
        PInvoke.SetBkColor(dc, TextPainter.ColorRef(palette.Field));
        PInvoke.DeleteObject(new HGDIOBJ(_brush.Value));
        _brush = PInvoke.CreateSolidBrush(TextPainter.ColorRef(palette.Field));
        return (nint)_brush.Value;
    }

    public void Dispose()
    {
        PInvoke.RemoveWindowSubclass(Handle, &SubclassProc, 1);
        PInvoke.DestroyWindow(Handle);
        PInvoke.DeleteObject(new HGDIOBJ(_brush.Value));
        _self.Free();
    }

    private void Close()
    {
        _accept = null;
        PInvoke.ShowWindow(Handle, SHOW_WINDOW_CMD.SW_HIDE);
        PInvoke.SetFocus(_parent);
    }

    private void Accept()
    {
        var length = PInvoke.GetWindowTextLength(Handle);
        var text = stackalloc char[length + 1];
        PInvoke.GetWindowText(Handle, text, length + 1);
        var accept = _accept;
        Close();
        accept?.Invoke(new string(text));
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT SubclassProc(HWND window, uint msg, WPARAM wParam, LPARAM lParam, nuint id, nuint data)
    {
        var self = (InlineEdit)GCHandle.FromIntPtr((nint)data).Target!;
        switch (msg)
        {
            case PInvoke.WM_KEYDOWN when wParam.Value == VkReturn:
                self.Accept();
                return default;
            case PInvoke.WM_KEYDOWN when wParam.Value == VkEscape:
                self.Close();
                return default;
            case PInvoke.WM_CHAR when wParam.Value is VkReturn or VkEscape:
                return default; // a single-line edit box beeps at these
            case PInvoke.WM_KILLFOCUS when self._accept != null:
                self._accept = null;
                PInvoke.ShowWindow(window, SHOW_WINDOW_CMD.SW_HIDE);
                break;
        }

        return PInvoke.DefSubclassProc(window, msg, wParam, lParam);
    }
}