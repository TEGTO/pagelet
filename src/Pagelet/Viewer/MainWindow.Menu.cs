using System.Drawing;
using Pagelet.Native;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Pagelet.Viewer;

// What a right click on the pages offers.
internal sealed unsafe partial class MainWindow
{
    private const int FromKeyboard = -1;

    // Null leaves the message to Windows.
    private nint? OpenMenu(LPARAM lParam)
    {
        var isFromKeyboard = (int)lParam.Value == FromKeyboard;
        var area = PageArea();
        var at = isFromKeyboard ? area.Location + (area.Size / 2) : ScreenPoint(lParam);
        if (_view is not { Viewport.IsEmpty: false } view || !area.Contains(at) || _showsOptions || _drag != Drag.None || _pointer!.IsDragging)
        {
            return null;
        }

        EndEditing(accept: true);
        view.DropNotice();
        view.Viewport.Stop();
        if (!isFromKeyboard)
        {
            view.Annotations.Select(view.Annotations.At(OnPageArea(at), _dpiScale));
        }

        Redraw();
        var items = MenuItems(view, isFromKeyboard ? null : OnPageArea(at));
        PInvoke.ClientToScreen(Handle, ref at);
        if (_actions.PickFromMenu(Handle, at, items, _palette.IsDark) is { } item && _view == view)
        {
            item.Run();
            _selectionBar = null;
            Redraw();
        }

        return 0;
    }

    private List<MenuItem?> MenuItems(DocumentView view, Point? at)
    {
        var items = new List<MenuItem?>();
        var canAnnotate = view.Annotations.Obstacle == null;
        if (at is { } point && view.Text.LinkAt(point) is { } link)
        {
            if (link.Address is { } address)
            {
                items.AddRange([new("Open link", string.Empty, () => _actions.OpenAddress(address)), new("Copy link address", string.Empty, () => _actions.CopyText(address)), null]);
            }
            else
            {
                items.AddRange([new("Go to linked page", string.Empty, () => view.Follow(link)), null]);
            }
        }

        if (canAnnotate && view.Annotations.Selected is { IsEditable: true })
        {
            items.AddRange([Item("Edit text", string.Empty, ViewCommand.EditNote), Item("Delete", "Del", ViewCommand.Delete), null]);
        }

        if (view.Text.Selection is { IsEmpty: false })
        {
            items.Add(Item("Copy", "Ctrl+C", ViewCommand.Copy));
            if (canAnnotate)
            {
                items.AddRange([Item("Highlight", "H", ViewCommand.Highlight), Item("Underline", "U", ViewCommand.Underline), Item("Strike out", "S", ViewCommand.StrikeOut)]);
            }

            items.Add(null);
        }

        var zoom = view.Viewport.Zoom.Mode;
        items.AddRange(
        [
            Item("Select all", "Ctrl+A", ViewCommand.SelectAll),
            Item("Find", "Ctrl+F", ViewCommand.Find),
            Item("Add or remove bookmark", "Ctrl+B", ViewCommand.ToggleBookmark),
            null,
            Item("Fit page", "Ctrl+0", ViewCommand.FitPage, zoom == ZoomMode.FitPage),
            Item("Fit width", "Ctrl+2", ViewCommand.FitWidth, zoom == ZoomMode.FitWidth),
            Item("Actual size", "Ctrl+1", ViewCommand.ActualSize),
            Item("Rotate left", "Ctrl+Shift+Minus", ViewCommand.RotateLeft),
            Item("Rotate right", "Ctrl+Shift+Plus", ViewCommand.RotateRight),
            null,
            Item("Dark mode", "D", ViewCommand.DarkPages, _settings.DarkPages),
            Item("Full screen", "F11", ViewCommand.FullScreen, _isFullScreen),
            null,
            Item("Save a copy", "Ctrl+Shift+S", ViewCommand.SaveCopy),
        ]);
        return items;

        MenuItem Item(string text, string keys, ViewCommand command, bool isChecked = false) => new(text, keys, () => Run(command), isChecked);
    }
}