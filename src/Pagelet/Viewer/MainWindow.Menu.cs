using System.Drawing;
using Pagelet.Native;
using Pagelet.Settings;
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
        ShowMenu(at, items);
        return 0;
    }

    private void ShowMenu(Point at, IReadOnlyList<MenuItem?> items)
    {
        var view = _view;
        PInvoke.ClientToScreen(Handle, ref at);
        if (_actions.PickFromMenu(Handle, at, items, _palette.IsDark) is { } item && _view == view)
        {
            item.Run();
            _selectionBar = null;
            Redraw();
        }
    }

    private void ChooseViewMode()
    {
        var button = BarItems.First(i => i.Command == ViewCommand.ViewMode).Bounds;
        ShowMenu(new Point(button.Left, button.Bottom),
        [
            Mode("Single page", ViewMode.SinglePage),
            Mode("Facing pages", ViewMode.FacingPages),
            Mode("Facing pages, first one alone", ViewMode.FacingWithCover),
            Mode("Overview", ViewMode.Overview),
            null,
            new("Continuous", string.Empty, () => Use(_settings with { IsContinuous = !_settings.IsContinuous }), _settings.IsContinuous),
        ]);

        MenuItem Mode(string text, ViewMode mode) => new(text, string.Empty, () => Use(_settings with { ViewMode = mode }), _settings.ViewMode == mode);

        void Use(AppSettings settings)
        {
            _tabs.ForEach(t => t.Viewport.Arrange(Arrangement.From(settings)));
            Change(settings);
        }
    }

    // Only what belongs to the thing that was clicked: everything else has a button.
    private List<MenuItem?> MenuItems(DocumentView view, Point? at)
    {
        var canAnnotate = view.Annotations.Obstacle == null;
        if (canAnnotate && view.Annotations.Selected is { IsEditable: true })
        {
            return [Item("Edit text", string.Empty, ViewCommand.EditNote), Item("Delete", "Del", ViewCommand.Delete)];
        }

        if (at is { } point && view.Text.LinkAt(point) is { } link)
        {
            return link.Address is { } address
                ? [new("Open link", string.Empty, () => _actions.OpenAddress(address)), new("Copy link address", string.Empty, () => _actions.CopyText(address))]
                : [new("Go to linked page", string.Empty, () => view.Follow(link))];
        }

        if (view.Text.Selection is { IsEmpty: false })
        {
            var copy = Item("Copy", "Ctrl+C", ViewCommand.Copy);
            return canAnnotate
                ? [copy, null, Item("Highlight", "H", ViewCommand.Highlight), Item("Underline", "U", ViewCommand.Underline), Item("Strike out", "S", ViewCommand.StrikeOut), Item("Squiggly", "G", ViewCommand.Squiggly)]
                : [copy];
        }

        var isMarked = view.Bookmarks.Any(b => b.Page == view.Viewport.CurrentPage);
        var page = at is { } clicked ? view.Viewport.ToPage(clicked).Page : view.Viewport.CurrentPage;
        return
        [
            Item(isMarked ? "Remove bookmark" : "Add bookmark", "Ctrl+B", ViewCommand.ToggleBookmark),
            new("Select page", string.Empty, () => view.Text.SelectPage(page)),
            null,
            Item("Show bookmarks", string.Empty, ViewCommand.ToggleBookmarkList) with { IsChecked = ShowsBookmarkList },
            Item("Show scroll bars", string.Empty, ViewCommand.ToggleScrollBars) with { IsChecked = _settings.ShowScrollBars },
            Item("Full screen", "F11", ViewCommand.FullScreen) with { IsChecked = _isFullScreen },
            null,
            Item("Save a copy", "Ctrl+Shift+S", ViewCommand.SaveCopy),
        ];

        MenuItem Item(string text, string keys, ViewCommand command) => new(text, keys, () => Run(command));
    }
}