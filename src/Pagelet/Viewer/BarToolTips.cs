using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Controls;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Pagelet.Viewer;

// Name and shortcut of each button and the path of each tab, shown by Windows on hover.
internal sealed unsafe class BarToolTips : IDisposable
{
    private readonly HWND _parent;
    private readonly HWND _handle;
    private int _count;

    public BarToolTips(HWND parent)
    {
        _parent = parent;
        fixed (char* name = "tooltips_class32")
        {
            _handle = PInvoke.CreateWindowEx(WINDOW_EX_STYLE.WS_EX_TOPMOST, name, null, WINDOW_STYLE.WS_POPUP | (WINDOW_STYLE)(PInvoke.TTS_ALWAYSTIP | PInvoke.TTS_NOPREFIX),
                0, 0, 0, 0, parent, HMENU.Null, HINSTANCE.Null, null);
        }
    }

    public void Update(IEnumerable<(Rectangle Bounds, string Tip)> items)
    {
        for (; _count > 0; _count--)
        {
            Send(PInvoke.TTM_DELTOOLW, _count - 1, Rectangle.Empty, string.Empty);
        }

        foreach (var (bounds, tip) in items)
        {
            Send(PInvoke.TTM_ADDTOOLW, _count++, bounds, tip);
        }
    }

    public void Dispose() => PInvoke.DestroyWindow(_handle);

    private void Send(uint message, int id, Rectangle bounds, string text)
    {
        fixed (char* start = text)
        {
            var tool = new TTTOOLINFOW
            {
                cbSize = (uint)sizeof(TTTOOLINFOW),
                uFlags = TOOLTIP_FLAGS.TTF_SUBCLASS,
                hwnd = _parent,
                uId = (nuint)id,
                rect = new RECT(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom),
                lpszText = start,
            };
            _ = PInvoke.SendMessage(_handle, message, 0, (nint)(&tool));
        }
    }
}