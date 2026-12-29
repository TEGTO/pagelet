using Pagelet.Native;
using Pagelet.Navigation;
using Pagelet.Selection;
using Pagelet.Settings;
using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace Pagelet.Viewer;

// What a right click on the pages, a tab or the contents offers.
internal sealed partial class MainWindow
{
    private const int FromKeyboard = -1;

    // Null leaves the message to Windows.
    private nint? OpenMenu(LPARAM lParam)
    {
        var isFromKeyboard = (int)lParam.Value == FromKeyboard;
        var area = PageArea();
        var at = isFromKeyboard ? area.Location + (area.Size / 2) : ScreenPoint(lParam);
        if (!isFromKeyboard && TabAt(at) is { } tab)
        {
            ShowMenu(at, TabMenuItems(_tabs[tab]));
            return 0;
        }

        if (!isFromKeyboard && !_showsOptions && _settings.SidebarPanel == SidebarPanel.Contents && _view?.Contents is { RowCount: > 0 } contents && Sidebar is { } sidebar && sidebar.ListArea.Contains(at))
        {
            EndEditing(accept: true);
            ShowMenu(at, ContentsMenuItems(_view, contents, sidebar.RowAt(at)));
            return 0;
        }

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
        _ = PInvoke.ClientToScreen(Handle, ref at);
        if (_actions.PickFromMenu(Handle, at, items, _palette.IsDark) is { } item && _view == view)
        {
            item.Run();
            _selectionBar = null;
            Redraw();
        }
    }

    private static List<MenuItem?> ContentsMenuItems(DocumentView view, ContentsTree contents, int? row)
    {
        List<MenuItem?> items = [];
        if (row is { } parent && contents.HasChildren(parent))
        {
            items.Add(new("Expand section", string.Empty, () => contents.SetOpen(true, parent)));
            items.Add(new("Collapse section", string.Empty, () => contents.SetOpen(false, parent)));
        }

        items.Add(new("Expand all", string.Empty, () => contents.SetOpen(true)));
        items.Add(new("Collapse all", string.Empty, () => contents.SetOpen(false)));
        if (row is { } at && contents[at] is { Page: >= 0 } entry && view.Annotations.Obstacle == null)
        {
            var isMarked = view.Bookmarks.Any(b => b.Page == entry.Page);
            items.Add(null);
            items.Add(new($"{(isMarked ? "Remove bookmark from" : "Add bookmark to")} page {view.LabelOf(entry.Page)}", string.Empty, () => view.Annotations.ToggleBookmark(entry.Page, entry.Target.Y, entry.Title)));
        }

        return items;
    }

    private List<MenuItem?> TabMenuItems(DocumentView tab)
    {
        var right = _tabs.Skip(_tabs.IndexOf(tab) + 1).ToList();
        List<MenuItem?> items = [new("Close", "Ctrl+W", () => CloseTabs([tab]))];
        if (_tabs.Count > 1)
        {
            items.Add(new("Close others", string.Empty, () => CloseTabs([.. _tabs.Where(t => t != tab)], stay: tab)));
        }

        if (right.Count > 0)
        {
            items.Add(new("Close tabs to the right", string.Empty, () => CloseTabs(right, stay: tab)));
        }

        items.Add(new("Close all", "Ctrl+Shift+W", () => CloseTabs(_tabs)));
        if (_closedTabs.Count > 0)
        {
            items.AddRange([null, new("Reopen closed tab", "Ctrl+Shift+T", ReopenTab)]);
        }

        return items;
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
            return [Item(IsOthers(view.Annotations.Selected) ? "Add your note" : "Edit text", string.Empty, ViewCommand.EditNote), Item("Delete", "Del", ViewCommand.Delete)];
        }

        if (at is { } point && view.Text.LinkAt(point) is { } link)
        {
            return link.Address is { } address
                ? [new("Open link", string.Empty, () => _actions.OpenAddress(address)), new("Copy link address", string.Empty, () => _actions.CopyText(address))]
                : [new("Go to linked page", string.Empty, () => view.Follow(link))];
        }

        if (view.Text.Selection is { IsEmpty: false } selection)
        {
            MenuItem?[] marks =
            [
                null,
                Item("Highlight", "H", ViewCommand.Highlight),
                Item("Underline", "U", ViewCommand.Underline),
                Item("Strike out", "S", ViewCommand.StrikeOut),
                Item("Squiggly", "G", ViewCommand.Squiggly),
                Item("Add note", "N", ViewCommand.Note),
            ];
            MenuItem?[] find = PhraseIn(view, selection) is { } phrase ? [new("Find in this PDF", string.Empty, () => Find(view, phrase))] : [];
            return
            [
                Item("Copy", "Ctrl+C", ViewCommand.Copy),
                .. find,
                .. canAnnotate ? marks : [],
                null,
                Item("Select all", "Ctrl+A", ViewCommand.SelectAll),
                Item("Clear selection", "Esc", ViewCommand.Cancel),
            ];
        }

        var isMarked = view.Bookmarks.Any(b => b.Page == view.Viewport.CurrentPage);
        var page = at is { } clicked ? view.Viewport.ToPage(clicked).Page : view.Viewport.CurrentPage;
        MenuItem?[] sidebar = [Item("Show sidebar", "F9", ViewCommand.ToggleSidebar) with { IsChecked = HasSidebar }];
        MenuItem?[] toolbar = [Item("Show toolbar", string.Empty, ViewCommand.ToggleToolbar) with { IsChecked = _settings.ShowToolbar }];
        return
        [
            Item(isMarked ? "Remove bookmark" : "Add bookmark", "Ctrl+B", ViewCommand.ToggleBookmark),
            new("Select page", string.Empty, () => view.Text.SelectPage(page)),
            Item("Select all", "Ctrl+A", ViewCommand.SelectAll),
            null,
            .. _isFullScreen ? [] : toolbar,
            .. _isFullScreen ? [] : sidebar,
            Item("Show scroll bars", string.Empty, ViewCommand.ToggleScrollBars) with { IsChecked = _settings.ShowScrollBars },
            Item("Full screen", "F11", ViewCommand.FullScreen) with { IsChecked = _isFullScreen },
            null,
            Item("Save a copy", "Ctrl+Shift+S", ViewCommand.SaveCopy),
        ];

        MenuItem Item(string text, string keys, ViewCommand command) => new(text, keys, () => Run(command));
    }

    // What is selected, if it is short enough to look for: nobody searches for a paragraph.
    private static string? PhraseIn(DocumentView view, TextSelection selection)
    {
        const int Longest = 100;
        if (selection.Start.Page != selection.End.Page)
        {
            return null;
        }

        var text = view.Text.TextOf(selection.Start.Page).Copy(selection.On(selection.Start.Page)).Trim();
        return text.Length is > 0 and <= Longest && !text.Contains('\n', StringComparison.Ordinal) ? text : null;
    }

    private void Find(DocumentView view, string phrase)
    {
        OpenSearch(view.Viewport);
        _search!.Text = phrase; // starts the search
        _selectionBar = null;
    }
}