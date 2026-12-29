using System.Drawing;
using Pagelet.Document;
using Pagelet.Native;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Pagelet.Viewer;

// M1 baseline: shows the first page, fitted to the width. Scrolling, zoom and rendering off the UI thread come in M2.
internal sealed unsafe class MainWindow : IDisposable
{
    private readonly PdfDocument _document;
    private readonly NativeWindow _window;
    private DibSurface? _frame;
    private Size _frameSize;

    public MainWindow(PdfDocument document)
    {
        _document = document;
        var bounds = new Rectangle(PInvoke.CW_USEDEFAULT, PInvoke.CW_USEDEFAULT, 1000, 1200);
        _window = new NativeWindow("Pagelet.Main", new WindowOptions(Style: WINDOW_STYLE.WS_OVERLAPPEDWINDOW, Bounds: bounds), OnMessage);
        PInvoke.SetWindowText(_window.Handle, $"{Path.GetFileName(document.Path)} - Pagelet");
    }

    public HWND Handle => _window.Handle;

    public void Show() => PInvoke.ShowWindow(_window.Handle, SHOW_WINDOW_CMD.SW_SHOWNORMAL);

    public void Dispose()
    {
        _window.Dispose();
        _frame?.Dispose();
    }

    private nint? OnMessage(uint msg, WPARAM wParam, LPARAM lParam)
    {
        switch (msg)
        {
            case PInvoke.WM_PAINT:
                Paint();
                return 0;
            case PInvoke.WM_ERASEBKGND:
                return 1; // Paint covers everything; erasing first would flicker
            case PInvoke.WM_SIZE:
                PInvoke.InvalidateRect(_window.Handle, (RECT*)null, false);
                return 0;
            case PInvoke.WM_DESTROY:
                PInvoke.PostQuitMessage(0);
                return 0;
            default:
                return null;
        }
    }

    private void Paint()
    {
        PInvoke.GetClientRect(_window.Handle, out var client);
        var size = new Size(client.Width, client.Height);
        var dc = PInvoke.BeginPaint(_window.Handle, out var paint);
        if (size.Width > 0 && size.Height > 0)
        {
            PInvoke.BitBlt(dc, 0, 0, size.Width, size.Height, FrameFor(size).Dc, 0, 0, ROP_CODE.SRCCOPY);
        }

        PInvoke.EndPaint(_window.Handle, paint);
    }

    private DibSurface FrameFor(Size size)
    {
        if (_frame != null && _frameSize == size)
        {
            return _frame;
        }

        _frame?.Dispose();
        _frame = new DibSurface(size);
        _frameSize = size;
        PageFrame.Draw(_document, page: 0, _frame.Pixels(), size);
        return _frame;
    }
}