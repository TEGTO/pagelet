using Pagelet.Annotations;
using Pagelet.Native;
using Pagelet.Navigation;
using Pagelet.Saving;
using Pagelet.Settings;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Pagelet.Viewer;

// What the window does outside itself.
internal sealed record WindowActions(Action<AppSettings> SaveSettings, Action<string> OpenAddress, Action<string> CopyText,
    Func<string, DocumentState?> RecallDocument, Action<IReadOnlyList<(string Path, DocumentState State)>> KeepStates,
    Func<HWND, SaveQuestion, bool, SaveChoice> AskToSave, Func<HWND, string, string?> PickCopy, Func<HWND, uint, uint?> PickColor,
    Func<HWND, Point, IReadOnlyList<MenuItem?>, bool, MenuItem?> PickFromMenu, ChangeStore Changes, Action<Session> KeepSession, Func<int, bool> IsKeyDown);

// What the mouse is over, and how its cursor looks there. A tab's close button also counts as its tab.
internal readonly record struct Hover(ViewCommand? Command, int? Tab, int? SidebarRow, PointerShape Shape, string? Address, bool OnSelectionBar, Annotation? Annotation)
{
    // The width of the line the tool would draw there, in pixels.
    public int Stroke { get; init; }
}

internal sealed unsafe partial class MainWindow : IDisposable
{
    private const uint WmDocumentReady = PInvoke.WM_APP;
    private const int VkShift = 0x10;
    private const int VkControl = 0x11;
    private const int MkShift = 0x4;
    private const int MkControl = 0x8;
    private const int VkMenu = 0x12;
    private const int VkReturn = 0x0D;
    private const int VkSpace = 0x20;
    private const nuint EdgeTimer = 1;
    private const uint EdgeTimerMilliseconds = 15;
    // Once nothing has been drawn for a while, memory that only makes the next frame faster goes back to Windows.
    private const nuint PauseTimer = 2;
    private const uint PauseMilliseconds = 2000;
    // Takes longer to get back: fonts and decoded pictures, and the pages of other tabs.
    private const nuint LongPauseTimer = 3;
    private const uint LongPauseMilliseconds = 30_000;
    private const int WheelNotch = 120;
    private const float WheelLine = 16;
    private const float LineStep = 48;
    private const float ZoomStep = 1.2f;
    private const float ScreenOverlap = 0.1f;

    private enum Drag
    {
        None,
        VerticalThumb,
        HorizontalThumb,
        SidebarEdge,
        SidebarThumb,
    }

    private readonly NativeWindow _window;
    private readonly WindowActions _actions;
    private AppSettings _settings;
    private Palette _palette;
    private float _dpiScale;
    private TextPainter _text;
    private Cursors _cursors;
    private DibSurface? _frame;
    private InlineEdit? _edit;
    private ViewCommand _editField;
    private Action<string> _acceptEdit = _ => { };
    private bool _acceptsOnLeaving;
    private InlineEdit? _rename;
    private Action<string> _acceptRename = _ => { };
    private InlineEdit? _search;
    private bool _matchCase;
    private int _searchFrom;
    private PagePointer? _pointer;
    private Hover _hover;
    private Point? _mouse;
    private SelectionBarState? _selectionBar;
    private BarToolTips? _tips;
    private (Rectangle?, bool, bool, AnnotationKind?) _tipsFor;
    private Drag _drag;
    private Point _dragStart;
    private (TimeSpan Time, int? Row, Point At) _lastRowPress;
    private double _dragX;
    private double _dragY;

    public MainWindow(AppSettings settings, WindowActions actions)
    {
        _settings = settings;
        _actions = actions;
        _palette = Palette.For(settings.Theme);
        var bounds = new Rectangle(PInvoke.CW_USEDEFAULT, PInvoke.CW_USEDEFAULT, 1000, 1000);
        _window = new NativeWindow("Pagelet.Main", new WindowOptions(Style: WINDOW_STYLE.WS_OVERLAPPEDWINDOW | WINDOW_STYLE.WS_CLIPCHILDREN, Bounds: bounds), OnMessage);
        _dpiScale = PInvoke.GetDpiForWindow(Handle) / 96f;
        _text = new TextPainter(_dpiScale);
        _cursors = new Cursors(_dpiScale);
        _ = PInvoke.SetWindowText(Handle, "Pagelet");
        PInvoke.DragAcceptFiles(Handle, true);
        FitToMonitor();
        if (settings.Window is { } place)
        {
            RestorePlace(place);
        }

        ApplyTheme();
    }

    public HWND Handle => _window.Handle;

    // For tests: what is on screen and where.
    public DocumentView? View => _view;

    public PointerShape Shape => _hover.Shape;

    public ViewCommand? Hovered => _hover.Command;

    public string? Address => _hover.Address;

    public Rectangle? SelectionBarBounds => SelectionItems is { Count: > 0 } items ? SelectionBar.Bounds(items, _dpiScale) : null;

    // Every button in the window.
    public IReadOnlyList<BarItem> BarItems =>
    [
        .. OptionsItems, // on top of the others
        .. EditorItems,
        .. SelectionItems,
        .. NoticeItems,
        .. _isFullScreen ? [] : TitleBar.Buttons(ClientSize.Width, _dpiScale, _tabs.Count, IsMaximized, !_settings.ShowToolbar),
        .. ShowsBar ? TopBar.Items(Bar, _dpiScale, IsSearching) : [],
        .. ShowsAnnotateBar ? AnnotateBar.Items(AnnotateRow, _dpiScale, StyledKind != null, StyledWidth?.Kind) : [],
        .. HasSidebar ? Viewer.Sidebar.Items(SidebarArea, _dpiScale) : [],
    ];

    public void Show() => PInvoke.ShowWindow(Handle, _settings.Window is { IsMaximized: true } ? SHOW_WINDOW_CMD.SW_SHOWMAXIMIZED : SHOW_WINDOW_CMD.SW_SHOWNORMAL);

    public void Dispose()
    {
        _tips?.Dispose();
        EndEditing(accept: false);
        DropFinishedEditors();
        _edit?.Dispose();
        _rename?.Dispose();
        _search?.Dispose();
        _password?.Dispose();
        foreach (var view in _tabs.Concat(_successors.Values))
        {
            view.Dispose();
        }

        _tabs.Clear();
        _window.Dispose();
        _cache.Dispose();
        _frame?.Dispose();
        _cursors.Dispose();
        _text.Dispose();
    }

    private float PixelsPerPoint => _dpiScale * 96 / 72;

    private int TabsHeight => _isFullScreen ? 0 : TitleBar.Height(_dpiScale);

    // Where it is hidden it comes while something is typed into it, but not for the field of the annotation tools. The options can hang from the title bar, except in full screen.
    private bool ShowsBar => (_settings.ShowToolbar && !_isFullScreen) || IsSearching || (_showsOptions ? _isFullScreen : _edit is { IsVisible: true } && _editField != ViewCommand.EditWidth);

    private Rectangle Bar => new(0, TabsHeight, ClientSize.Width, ShowsBar ? TopBar.Height(_dpiScale) : 0);

    private bool HasSidebar => _settings.ShowSidebar && _view != null && !_isFullScreen;

    private Rectangle SidebarArea
    {
        get
        {
            var client = ClientSize;
            var least = Viewer.Sidebar.MinWidth * _dpiScale;
            var width = HasSidebar ? (int)Math.Clamp(_settings.SidebarWidth * _dpiScale, least, Math.Max(least, client.Width / 2f)) : 0;
            return Rectangle.FromLTRB(0, Math.Min(AnnotateRow.Bottom, client.Height), Math.Min(width, client.Width), client.Height);
        }
    }

    private Sidebar? Sidebar => HasSidebar ? new Sidebar(_view!, _settings.SidebarPanel, SidebarArea, _dpiScale) : null;

    private bool IsSearching => _search is { IsVisible: true };

    private static TimeSpan Now => Stopwatch.GetElapsedTime(0);

    private PagePointer NewPointer(DocumentView view) =>
        new(view.Viewport, view.Text, view.Annotations, _dpiScale, TimeSpan.FromMilliseconds(PInvoke.GetDoubleClickTime())) { Tool = _tool };

    private nint? OnMessage(uint msg, WPARAM wParam, LPARAM lParam) => OnFrameMessage(msg, wParam, lParam) ?? msg switch
    {
        PInvoke.WM_PAINT => Done(Paint),
        PInvoke.WM_ERASEBKGND => 1, // Paint covers everything; erasing first would flicker
        // A minimized window has no size; laying out the pages for it would lose the place.
        PInvoke.WM_SIZE when wParam.Value == PInvoke.SIZE_MINIMIZED => Done(() => _view?.Rest()),
        PInvoke.WM_SIZE => Done(Resize),
        WmDocumentReady => Done(CollectAll),
        WmEditorDone => Done(DropFinishedEditors),
        PInvoke.WM_LBUTTONDOWN or PInvoke.WM_KEYDOWN or PInvoke.WM_SYSKEYDOWN when EndAutoScroll() => 0,
        PInvoke.WM_KEYDOWN or PInvoke.WM_SYSKEYDOWN => KeyDown((int)wParam.Value),
        PInvoke.WM_MOUSEWHEEL => Done(() => Wheel((short)(wParam.Value >> 16), ScreenPoint(lParam), (int)wParam.Value, horizontal: false)),
        PInvoke.WM_MOUSEHWHEEL => Done(() => Wheel(-(short)(wParam.Value >> 16), ScreenPoint(lParam), (int)wParam.Value, horizontal: true)),
        PInvoke.WM_LBUTTONDOWN => Done(() => MouseDown(ClientPoint(lParam), ((int)wParam.Value & MkShift) != 0)),
        PInvoke.WM_MOUSEMOVE => Done(() => MouseMove(ClientPoint(lParam))),
        PInvoke.WM_MOUSELEAVE => Done(() => MouseLeave(fromFrame: false)),
        PInvoke.WM_MBUTTONDOWN => Done(() => MiddleDown(ClientPoint(lParam))),
        PInvoke.WM_MBUTTONUP => Done(MiddleUp),
        PInvoke.WM_LBUTTONUP => Done(() => MouseUp(ClientPoint(lParam))),
        PInvoke.WM_CAPTURECHANGED => Done(() =>
        {
            (_drag, _autoScrollFrom) = (Drag.None, null);
            _pointer?.Cancel();
        }),
        PInvoke.WM_CONTEXTMENU => OpenMenu(lParam),
        PInvoke.WM_SETCURSOR => SetCursor(new HWND((void*)wParam.Value), (uint)lParam.Value & 0xFFFF),
        PInvoke.WM_TIMER when wParam.Value == EdgeTimer => Done(ScrollAtEdge),
        PInvoke.WM_TIMER when wParam.Value is PauseTimer or LongPauseTimer => Done(() => FreeMemory(wParam.Value)),
        PInvoke.WM_COMMAND when wParam.Value >> 16 == PInvoke.EN_CHANGE && _search?.Handle.Value == (void*)lParam.Value => Done(SearchTextChanged),
        PInvoke.WM_DROPFILES => Done(() => Drop(new HDROP((void*)wParam.Value))),
        PInvoke.WM_CTLCOLOREDIT => EditAt(lParam)?.Colors(new HDC((void*)wParam.Value), _editing is { Note: { } note } && _editing.Editor.Handle.Value == (void*)lParam.Value ? NoteCard.On(_palette, note.Color) : _palette),
        PInvoke.WM_SETTINGCHANGE => Done(ApplyTheme),
        PInvoke.WM_DPICHANGED => Done(() => DpiChanged((int)(wParam.Value & 0xFFFF), *(RECT*)lParam.Value)),
        PInvoke.WM_CLOSE when !CanCloseWindow() => 0,
        // Windows then says that Pagelet holds it up, and the question is there when the user looks.
        PInvoke.WM_QUERYENDSESSION when _tabs.Exists(t => t.Annotations.HasChanges) => Done(() => Run(ViewCommand.CloseWindow)),
        PInvoke.WM_ENDSESSION when wParam.Value != 0 => Done(KeepSession), // Windows ends the process without closing the window
        PInvoke.WM_DESTROY => Done(() =>
        {
            KeepSession();
            PInvoke.PostQuitMessage(0);
        }),
        _ => null,
    };

    private static nint Done(Action action)
    {
        action();
        return 0;
    }

    private void Run(ViewCommand command)
    {
        EndEditing(accept: true);
        if (OptionsPanel.Has(command))
        {
            RunOption(command);
            return;
        }

        if (_showsOptions)
        {
            ShowOptions(false);
            if (command is ViewCommand.Options or ViewCommand.Cancel)
            {
                return;
            }
        }

        if (_view is { } shown)
        {
            shown.DropNotice();
            if (!shown.Viewport.IsEmpty && RunAnnotating(command, shown))
            {
                Redraw();
                return;
            }
        }

        switch (command)
        {
            case ViewCommand.Open:
                if (FileDialog.AskForPdf(Handle) is { } path)
                {
                    Open(path);
                }

                return;
            case ViewCommand.Options:
                ShowOptions(true);
                return;
            case ViewCommand.DarkPages:
                Change(_settings.DarkPages
                    ? _settings with { DarkPages = false, Theme = _settings.ThemeBefore }
                    : _settings with { DarkPages = true, Theme = Theme.Dark, ThemeBefore = _settings.Theme });
                ApplyTheme();
                return;
            case ViewCommand.ViewMode:
                ChooseViewMode();
                return;
            case ViewCommand.ShowContents:
                Change(_settings with { SidebarPanel = SidebarPanel.Contents });
                return;
            case ViewCommand.ShowThumbnails:
                Change(_settings with { SidebarPanel = SidebarPanel.Thumbnails });
                return;
            case ViewCommand.ShowBookmarks:
                Change(_settings with { SidebarPanel = SidebarPanel.Bookmarks });
                return;
            case ViewCommand.ShowNotes:
                Change(_settings with { SidebarPanel = SidebarPanel.Notes });
                return;
            case ViewCommand.Annotate:
                var opens = !ShowsAnnotateBar;
                _settings = _settings with { ShowAnnotateBar = opens };
                _view?.Annotations.Select(null);
                TakeTool(opens && _view is { Annotations.Obstacle: null } ? new Tool(AnnotationKind.Pen, _settings.Tools[AnnotationKind.Pen]) : null);
                _actions.SaveSettings(_settings);
                return;
            case ViewCommand.CloseTab:
                CloseTab(ActiveTab);
                return;
            case ViewCommand.CloseAllTabs:
                CloseTabs(_tabs);
                return;
            case ViewCommand.ReopenTab:
                ReopenTab();
                return;
            case ViewCommand.NextTab:
                StepTab(1);
                return;
            case ViewCommand.PreviousTab:
                StepTab(-1);
                return;
            case ViewCommand.FullScreen:
            case ViewCommand.Cancel when _isFullScreen && !IsSearching && _view?.Text.Selection is null or { IsEmpty: true }:
                ToggleFullScreen();
                return;
            case ViewCommand.Minimize:
                SystemCommand(PInvoke.SC_MINIMIZE);
                return;
            case ViewCommand.Maximize:
                SystemCommand(PInvoke.SC_MAXIMIZE);
                return;
            case ViewCommand.Restore:
                SystemCommand(PInvoke.SC_RESTORE);
                return;
            case ViewCommand.CloseWindow:
                _ = PInvoke.PostMessage(Handle, PInvoke.WM_CLOSE, 0, 0);
                return;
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
                        view.Jump(v => v.GoTo(page));
                    }
                });
                break;
            case ViewCommand.EditZoom:
                Edit(command, ZoomText(viewport).TrimEnd('%'), text =>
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
            case ViewCommand.PreviousPage:
                viewport.StepPage(-1, _settings.SmoothScrolling ? Now : null);
                break;
            case ViewCommand.NextPage:
                viewport.StepPage(1, _settings.SmoothScrolling ? Now : null);
                break;
            case ViewCommand.PageUp:
                PageStep(viewport, -1);
                break;
            case ViewCommand.PageDown:
                PageStep(viewport, 1);
                break;
            case ViewCommand.LineUp:
                Scroll(viewport, 0, -LineStep * _dpiScale);
                break;
            case ViewCommand.LineDown:
                Scroll(viewport, 0, LineStep * _dpiScale);
                break;
            case ViewCommand.ScrollLeft:
                Scroll(viewport, -LineStep * _dpiScale, 0);
                break;
            case ViewCommand.ScrollRight:
                Scroll(viewport, LineStep * _dpiScale, 0);
                break;
            case ViewCommand.Start:
                viewport.ScrollTo(viewport.X, 0);
                break;
            case ViewCommand.End:
                viewport.ScrollTo(viewport.X, viewport.Layout.Height);
                break;
            case ViewCommand.Back:
                view.Back();
                break;
            case ViewCommand.Forward:
                view.Forward();
                break;
            case ViewCommand.Copy:
                view.Text.Copy();
                _selectionBar = null;
                break;
            case ViewCommand.SelectAll:
                view.Text.SelectAll();
                break;
            case ViewCommand.Cancel when view.Text.Selection is { IsEmpty: false }:
                view.Text.Deselect();
                _selectionBar = null;
                break;
            case ViewCommand.CloseFind or ViewCommand.Cancel:
                CloseSearch(view);
                break;
            case ViewCommand.Find:
                OpenSearch(viewport);
                break;
            case ViewCommand.FindNext or ViewCommand.FindPrevious when !IsSearching:
                OpenSearch(viewport);
                break;
            case ViewCommand.FindNext:
                view.Text.StepMatch(1);
                break;
            case ViewCommand.FindPrevious:
                view.Text.StepMatch(-1);
                break;
            case ViewCommand.MatchCase:
                _matchCase = !_matchCase;
                SearchTextChanged();
                break;
            default:
                break;
        }
    }

    private void Change(AppSettings settings)
    {
        _settings = settings;
        _actions.SaveSettings(settings);
        Resize();
    }

    private void Scroll(Viewport viewport, double x, double y)
    {
        if (_settings.SmoothScrolling)
        {
            viewport.GlideBy(x, y, Now);
        }
        else
        {
            viewport.ScrollBy(x, y);
        }
    }

    private void PageStep(Viewport viewport, int direction)
    {
        // With the annotation tools open not all of the page is visible, so its end would be skipped.
        if (viewport.Zoom.Mode == ZoomMode.FitPage && !ShowsAnnotateBar)
        {
            viewport.StepPage(direction);
        }
        else
        {
            Scroll(viewport, 0, direction * viewport.Size.Height * (1 - ScreenOverlap));
        }
    }

    internal static float? ParseZoom(string text) =>
        float.TryParse(text.Replace("%", string.Empty).Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var percent) && percent > 0 ? percent / 100 : null;

    private static string ZoomText(Viewport viewport) => string.Create(CultureInfo.InvariantCulture, $"{viewport.CurrentFactor * 100:F0}%");

    private void Edit(ViewCommand field, string text, Action<string> accept, bool acceptsOnLeaving = false)
    {
        _edit ??= new InlineEdit(Handle, PInvoke.ES_CENTER, EditKey, lostFocus: LeaveEdit);
        (_editField, _acceptEdit, _acceptsOnLeaving) = (field, accept, acceptsOnLeaving);
        _edit.Text = text;
        _edit.Show();
        Resize(); // this brings the bar where it is hidden
        _edit.Place(BarItems.Concat(OptionsItems).First(i => i.Command == field).Bounds, _text);
    }

    private void Rename(DocumentView view, Bookmark bookmark, Rectangle field)
    {
        _rename ??= new InlineEdit(Handle, PInvoke.ES_LEFT, RenameKey, lostFocus: () => EndRename(accept: true));
        _acceptRename = title =>
        {
            if (title.Length > 0 && title != bookmark.Title)
            {
                view.Annotations.Edit(bookmark.Page, d => d.RenameBookmark(bookmark.Id, title));
            }
        };
        _rename.Text = bookmark.Title;
        _rename.Place(field, _text);
        _rename.Show();
    }

    // Enter or a click elsewhere accepts; Esc gives up.
    private bool RenameKey(int key)
    {
        if (key != VkReturn && KeyMap.Find(key, ctrl: false, shift: false) != ViewCommand.Cancel)
        {
            return RunWindowKey(key);
        }

        EndRename(accept: key == VkReturn);
        return true;
    }

    private void EndRename(bool accept)
    {
        if (_rename is { IsVisible: true })
        {
            _rename.Hide(); // no longer visible when this takes the focus away, which leads back here
            if (accept)
            {
                _acceptRename(_rename.Text.Trim());
            }

            Redraw();
        }
    }

    private void LeaveEdit()
    {
        if (_edit is { IsVisible: true })
        {
            HideEdit();
            if (_acceptsOnLeaving)
            {
                _acceptEdit(_edit.Text);
            }
        }
    }

    private void HideEdit()
    {
        if (_edit is { IsVisible: true })
        {
            _edit.Hide();
            Resize();
        }
    }

    // Enter accepts and Esc gives up. So does a click elsewhere, except in the options.
    private bool EditKey(int key)
    {
        if (KeyMap.Find(key, ctrl: false, shift: false) == ViewCommand.Cancel)
        {
            HideEdit();
            return true;
        }

        if (key != VkReturn)
        {
            return RunWindowKey(key);
        }

        HideEdit();
        _acceptEdit(_edit!.Text);
        Redraw();
        return true;
    }

    // Shortcuts that work while typing too.
    private bool RunWindowKey(int key)
    {
        var command = KeyMap.Find(key, IsDown(VkControl), IsDown(VkShift));
        if (command is not (ViewCommand.Open or ViewCommand.CloseTab or ViewCommand.CloseAllTabs or ViewCommand.ReopenTab or ViewCommand.NextTab or ViewCommand.PreviousTab or ViewCommand.ToggleSidebar or ViewCommand.FullScreen or ViewCommand.Save or ViewCommand.SaveCopy or ViewCommand.Options))
        {
            return false;
        }

        Run(command.Value);
        return true;
    }

    private InlineEdit? EditAt(LPARAM handle) => Array.Find([_search, _edit, _rename, _password, _editing?.Editor], e => e?.Handle.Value == (void*)handle.Value);

    private void OpenSearch(Viewport viewport)
    {
        _search ??= new InlineEdit(Handle, PInvoke.ES_LEFT, SearchKey);
        if (!IsSearching)
        {
            _searchFrom = viewport.CurrentPage;
        }

        _search.Show();
        Resize();
        SearchTextChanged();
    }

    private void CloseSearch(DocumentView? view)
    {
        if (IsSearching)
        {
            _search!.Hide();
            view?.Text.EndSearch();
            Resize();
        }
    }

    private bool SearchKey(int key)
    {
        ViewCommand? step = IsDown(VkShift) ? ViewCommand.FindPrevious : ViewCommand.FindNext;
        var command = key == VkReturn ? step : KeyMap.Find(key, IsDown(VkControl), IsDown(VkShift));
        if (command is not (ViewCommand.Find or ViewCommand.FindNext or ViewCommand.FindPrevious or ViewCommand.Cancel or ViewCommand.PageUp or ViewCommand.PageDown) || key == VkSpace)
        {
            return RunWindowKey(key);
        }

        Run(command == ViewCommand.Cancel ? ViewCommand.CloseFind : command.Value);
        return true;
    }

    private void SearchTextChanged()
    {
        if (_view is { Viewport.IsEmpty: false } view && IsSearching)
        {
            _searchFrom = view.Text.Results?.Current?.Page ?? _searchFrom;
            view.Text.Search(_search!.Text, _matchCase, _searchFrom);
            Redraw();
        }
    }

    private nint? KeyDown(int key)
    {
        if (KeyMap.Find(key, IsDown(VkControl), IsDown(VkShift), IsDown(VkMenu)) is not { } command)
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

        EndEditing(accept: true);
        if (_editField == ViewCommand.EditWidth)
        {
            LeaveEdit(); // its field may move with the page
        }

        _ = EndAutoScroll();
        var isZoom = (keys & MkControl) != 0;
        if (!isZoom && !horizontal && Sidebar is { } sidebar && SidebarArea.Contains(at))
        {
            sidebar.Rows.ScrollTo(sidebar.Rows.Y - WheelDistance(delta, sidebar.ListArea.Height));
        }
        else if (isZoom)
        {
            var on = OnPageArea(at);
            view.Viewport.ZoomBy(MathF.Pow(ZoomStep, delta / (float)WheelNotch), new Point(Math.Max(0, on.X), Math.Max(0, on.Y)));
        }
        else
        {
            var sideways = horizontal || (keys & MkShift) != 0;
            var distance = -WheelDistance(delta, sideways ? view.Viewport.Size.Width : view.Viewport.Size.Height);
            var (x, y) = sideways ? (distance, 0f) : (0f, distance);
            if (delta % WheelNotch == 0)
            {
                Scroll(view.Viewport, x, y);
            }
            else
            {
                view.Viewport.ScrollBy(x, y); // a touchpad: its many small steps are smooth already and should not lag
            }
        }

        Redraw();
    }

    // As far as the mouse settings of Windows say: some lines, or a whole screen.
    private float WheelDistance(int delta, int screen)
    {
        uint lines = 3;
        _ = PInvoke.SystemParametersInfo(SYSTEM_PARAMETERS_INFO_ACTION.SPI_GETWHEELSCROLLLINES, 0, &lines, 0);
        return delta / (float)WheelNotch * (lines == uint.MaxValue ? screen : Math.Min(lines * WheelLine * _dpiScale, screen));
    }

    private void MouseDown(Point at, bool shift)
    {
        _view?.Viewport.Stop();
        // Not for the page behind it. Taking the focus would close the editor first.
        if (_editing != null && EditorFrame(_editing).Contains(at))
        {
            if (CommandAt(at) == ViewCommand.CloseNote)
            {
                EndEditing(accept: true);
            }

            return;
        }

        _ = PInvoke.SetFocus(Handle);
        // With Shift the click extends the selection, even below the toolbar beside it.
        if (!(shift && SelectionBarBounds?.Contains(at) == true) && CommandAt(at) is { } command)
        {
            Run(command);
            _selectionBar = null;
            return;
        }

        _selectionBar = null;
        if (OptionsBounds is { } options)
        {
            if (!options.Contains(at))
            {
                ShowOptions(false);
            }

            return;
        }

        _view?.DropNotice();

        if (TabAt(at) is { } tab)
        {
            if (IsOnClose(at, tab))
            {
                CloseTab(tab);
            }
            else
            {
                Activate(tab);
            }

            return;
        }

        if (at.Y < AnnotateRow.Bottom || PressSidebar(at))
        {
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
        if (VerticalBar(view.Viewport) is { Needed: true } vertical && at.X >= PageArea().Right - ThumbArea)
        {
            _drag = Drag.VerticalThumb;
            JumpToThumb(vertical, at.Y - PageArea().Top, y => view.Viewport.ScrollTo(view.Viewport.X, y));
            _dragY = VerticalBar(view.Viewport).ThumbStart;
        }
        else if (HorizontalBar(view.Viewport) is { Needed: true } horizontal && at.Y >= PageArea().Bottom - ThumbArea)
        {
            _drag = Drag.HorizontalThumb;
            JumpToThumb(horizontal, at.X - PageArea().Left, x => view.Viewport.ScrollTo(x, view.Viewport.Y));
            _dragX = HorizontalBar(view.Viewport).ThumbStart;
        }
        else
        {
            _pointer!.Press(OnPageArea(at), shift, Now);
            _mouse = at;
            _ = UpdateHover();
        }

        _ = PInvoke.SetCapture(Handle);
        Redraw();
    }

    // False when the press belongs to the pages.
    private bool PressSidebar(Point at)
    {
        if (Sidebar is not { } sidebar || !(sidebar.IsOnEdge(at) || SidebarArea.Contains(at)))
        {
            return false;
        }

        if (sidebar.IsOnEdge(at))
        {
            _drag = Drag.SidebarEdge;
        }
        else if (sidebar.IsOnScrollBar(at))
        {
            _drag = Drag.SidebarThumb;
            JumpToThumb(sidebar.ScrollBar, at.Y - sidebar.ListArea.Top, sidebar.Rows.ScrollTo);
            (_dragStart, _dragY) = (at, sidebar.ScrollBar.ThumbStart);
        }
        else if (sidebar.RenameAt(at) is var (bookmark, field))
        {
            Rename(_view!, bookmark, field);
        }
        else
        {
            var (last, slack) = (_lastRowPress, 4 * _dpiScale);
            var isDouble = Now - last.Time <= TimeSpan.FromMilliseconds(PInvoke.GetDoubleClickTime()) && last.Row == sidebar.RowAt(at) && Math.Abs(at.X - last.At.X) <= slack && Math.Abs(at.Y - last.At.Y) <= slack;
            _lastRowPress = isDouble ? default : (Now, sidebar.RowAt(at), at);
            sidebar.Click(at, isDouble);
        }

        if (_drag != Drag.None)
        {
            _ = PInvoke.SetCapture(Handle);
        }

        Redraw();
        return true;
    }

    // A press beside the thumb brings its middle there first.
    private static void JumpToThumb(ScrollBar bar, int at, Action<double> scrollTo)
    {
        if (at < bar.ThumbStart || at > bar.ThumbStart + bar.ThumbLength)
        {
            scrollTo(bar.PositionFor(at - (bar.ThumbLength / 2)));
        }
    }

    private void MouseUp(Point at)
    {
        var selected = _pointer is { IsSelecting: true };
        var (link, annotation, draft, wasSelected) = _pointer?.Release() ?? default;
        if (_drag == Drag.SidebarEdge)
        {
            _actions.SaveSettings(_settings);
        }

        _ = PInvoke.ReleaseCapture();
        _ = PInvoke.KillTimer(Handle, EdgeTimer);
        if (_view is not { } view)
        {
            return;
        }

        if (link?.Address != null)
        {
            _actions.OpenAddress(link.Address);
        }
        else if (link != null)
        {
            view.Follow(link);
        }
        else if (draft != null)
        {
            FinishDrawing(view, draft);
        }
        else if (annotation != null)
        {
            view.Annotations.Select(annotation);
            if (view.Annotations.Obstacle == null && !IsOthers(annotation) && (annotation.Kind == AnnotationKind.Note || annotation == view.Annotations.NoteMarkAt(OnPageArea(at), _dpiScale) || (annotation.Kind == AnnotationKind.TextBox && (wasSelected || _tool?.Kind == AnnotationKind.TextBox))))
            {
                EditText(view, annotation);
            }
        }
        else if (selected && view.Text.Selection is { IsEmpty: false } selection)
        {
            if (_tool != null)
            {
                view.Annotations.Mark(_tool.Kind, selection, _tool.Style.Color);
                view.Text.Deselect();
            }
            else
            {
                _selectionBar = new SelectionBarState(OnPageArea(at), view.Viewport.Place, view.Viewport.X, view.Viewport.Rotation);
            }
        }

        Redraw();
    }

    private void MouseMove(Point at)
    {
        TrackMouse(at, inFrame: false);
        if (_autoScrollFrom != null)
        {
            Redraw();
            return;
        }

        if (_view is { } view && (_drag != Drag.None || _pointer!.IsDragging))
        {
            var viewport = view.Viewport;
            switch (_drag)
            {
                case Drag.VerticalThumb:
                    viewport.ScrollTo(viewport.X, VerticalBar(viewport).PositionFor((int)_dragY + at.Y - _dragStart.Y));
                    break;
                case Drag.HorizontalThumb:
                    viewport.ScrollTo(HorizontalBar(viewport).PositionFor((int)_dragX + at.X - _dragStart.X), viewport.Y);
                    break;
                case Drag.SidebarEdge:
                    var widest = Math.Max(Viewer.Sidebar.MinWidth, ClientSize.Width / 2f / _dpiScale);
                    _settings = _settings with { SidebarWidth = Math.Clamp(at.X / _dpiScale, Viewer.Sidebar.MinWidth, widest) };
                    Resize();
                    break;
                case Drag.SidebarThumb:
                    Sidebar?.Rows.ScrollTo(Sidebar.ScrollBar.PositionFor((int)_dragY + at.Y - _dragStart.Y));
                    break;
                default:
                    _pointer!.Move(OnPageArea(at));
                    if (_pointer.IsAtEdge)
                    {
                        _ = PInvoke.SetTimer(Handle, EdgeTimer, EdgeTimerMilliseconds, null);
                    }

                    break;
            }

            Redraw();
            return;
        }

        if (_tips == null && !PageArea().Contains(at))
        {
            _tips = new BarToolTips(Handle);
            UpdateToolTips();
        }

        if (UpdateHover())
        {
            Redraw();
        }
    }

    // The mouse may rest while the pages move under it, so painting asks too. True if something looks different now.
    private bool UpdateHover()
    {
        var before = _hover;
        _hover = _mouse is { } at ? HoverAt(at) : default;
        if (_mouse != null && (_hover.Shape, _hover.Stroke) != (before.Shape, before.Stroke))
        {
            _ = PInvoke.SetCursor(_cursors.Get(_hover.Shape, _hover.Stroke));
        }

        return before != _hover;
    }

    private Hover HoverAt(Point at)
    {
        if (_autoScrollFrom != null)
        {
            return new Hover(null, null, null, PointerShape.Move, null, false, null);
        }

        if (OptionsBounds?.Contains(at) == true || (_editing != null && EditorFrame(_editing).Contains(at)))
        {
            return new Hover(CommandAt(at), null, null, PointerShape.Arrow, null, false, null);
        }

        if (NoticeItems is [var close] && close.Bounds.Contains(at) && _pointer is not { IsDragging: true })
        {
            return new Hover(close.Command, null, null, PointerShape.Arrow, null, false, null);
        }

        var tab = TabAt(at);
        var hover = new Hover(tab != null && IsOnClose(at, tab.Value) ? ViewCommand.CloseTab : CommandAt(at), tab, null, PointerShape.Arrow, null, SelectionBarBounds?.Contains(at) == true, null);
        if (_drag == Drag.SidebarEdge || (_drag == Drag.None && !hover.OnSelectionBar && _pointer is not { IsDragging: true } && Sidebar?.IsOnEdge(at) == true))
        {
            return hover with { Shape = PointerShape.Resize };
        }

        if (_view is not { Viewport.IsEmpty: false } view || hover.OnSelectionBar || _drag != Drag.None)
        {
            return hover;
        }

        if (!_pointer!.IsDragging && (!PageArea().Contains(at) || IsOnScrollBar(view.Viewport, at)))
        {
            return Sidebar is { } sidebar ? hover with { SidebarRow = sidebar.RowAt(at), Command = sidebar.ButtonAt(at) ?? hover.Command } : hover;
        }

        var shape = _pointer.ShapeAt(OnPageArea(at));
        var annotation = view.Annotations.At(OnPageArea(at), _dpiScale);
        return hover with
        {
            Shape = shape,
            Address = shape == PointerShape.Link && !view.Annotations.CanMove(annotation) ? view.Text.LinkAt(OnPageArea(at))?.Address : null,
            Annotation = _pointer.IsDragging ? null : annotation,
            Stroke = shape == PointerShape.Draw && _tool is { Kind: not AnnotationKind.Note } ? Math.Max(1, (int)MathF.Round(_tool.Style.Width * view.Viewport.Layout[view.Viewport.ToPage(OnPageArea(at)).Page].Scale)) : 0,
        };
    }

    private nint? SetCursor(HWND window, uint part)
    {
        if (window != Handle || part != PInvoke.HTCLIENT)
        {
            return null;
        }

        _ = PInvoke.SetCursor(_cursors.Get(_hover.Shape, _hover.Stroke));
        return 1;
    }

    private void ScrollAtEdge()
    {
        if (_pointer is { IsAtEdge: true })
        {
            _pointer.ScrollAtEdge();
            Redraw();
        }
        else
        {
            _ = PInvoke.KillTimer(Handle, EdgeTimer);
        }
    }

    private ViewCommand? CommandAt(Point at) => (OptionsBounds?.Contains(at) == true ? OptionsItems : BarItems).Where(i => i.Bounds.Contains(at)).Select(i => (ViewCommand?)i.Command).FirstOrDefault();

    private int? TabAt(Point at)
    {
        var index = _isFullScreen ? -1 : TabItems.ToList().FindIndex(t => t.Bounds.Contains(at));
        return index < 0 ? null : index;
    }

    private bool IsOnClose(Point at, int tab) => TabItems[tab].Close?.Contains(at) == true;

    private bool IsOnScrollBar(Viewport viewport, Point at) =>
        (VerticalBar(viewport).Needed && at.X >= PageArea().Right - ThumbArea) || (HorizontalBar(viewport).Needed && at.Y >= PageArea().Bottom - ThumbArea);

    private Point OnPageArea(Point at) => new(at.X - PageArea().Left, at.Y - PageArea().Top);

    // After the window or the search box changed the bar.
    private void LayoutBar()
    {
        UpdateToolTips();
        if (IsSearching)
        {
            _search!.Place(TopBar.SearchText(Bar, _dpiScale), _text);
        }
    }

    private void UpdateToolTips() =>
        _tips?.Update([.. TabItems.Zip(_tabs, (item, view) => (item.Bounds, view.Path)), .. BarItems.Where(i => OptionsBounds?.IntersectsWith(i.Bounds) != true).Select(i => (i.Bounds, i.Tip))]);

    private void Drop(HDROP files)
    {
        var paths = new string[PInvoke.DragQueryFile(files, uint.MaxValue, null, 0)];
        for (var i = 0u; i < paths.Length; i++)
        {
            var length = PInvoke.DragQueryFile(files, i, null, 0);
            var buffer = new char[length + 1];
            fixed (char* start = buffer)
            {
                _ = PInvoke.DragQueryFile(files, i, start, length + 1);
            }

            paths[i] = new string(buffer, 0, (int)length);
        }

        PInvoke.DragFinish(files);
        foreach (var path in paths)
        {
            Open(path);
        }
    }

    private void Resize()
    {
        if (PInvoke.IsIconic(Handle))
        {
            return;
        }

        EndRename(accept: true);
        var area = PageArea().Size;
        _cache.Limit = Math.Clamp((long)(CachedScreens * 4 * area.Width * area.Height), LeastCache, CacheLimit);
        _view?.Viewport.Resize(PageArea().Size, PixelsPerPoint, AnnotateRow.Height);
        LayoutBar();
        PlaceEditor();
        AskForPassword();
        Redraw();
    }

    private void DpiChanged(int dpi, RECT suggested)
    {
        _dpiScale = dpi / 96f;
        _text.Dispose();
        _text = new TextPainter(_dpiScale);
        _cursors.Dispose();
        _cursors = new Cursors(_dpiScale);
        _pointer = _view == null ? null : NewPointer(_view);
        _ = PInvoke.SetWindowPos(Handle, HWND.Null, suggested.left, suggested.top, suggested.Width, suggested.Height,
            SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
        Resize();
    }

    // Tall enough for a page where the monitor allows it.
    private void FitToMonitor()
    {
        var info = Monitor();
        _ = PInvoke.GetWindowRect(Handle, out var window);
        var width = Math.Min((int)(1000 * _dpiScale), info.rcWork.Width);
        var height = Math.Min((int)(1200 * _dpiScale), info.rcWork.Height);
        _ = PInvoke.SetWindowPos(Handle, HWND.Null, Math.Clamp(window.left, info.rcWork.left, info.rcWork.right - width),
            Math.Clamp(window.top, info.rcWork.top, info.rcWork.bottom - height), width, height,
            SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_FRAMECHANGED);
    }

    private void ApplyTheme()
    {
        _palette = Palette.For(_settings.Theme);
        // The caption colour is ignored before Windows 11; the dark flag still gives Windows 10 a dark title bar.
        int dark = _palette.IsDark ? 1 : 0;
        var caption = TextPainter.ColorRef(_palette.Canvas);
        _ = PInvoke.DwmSetWindowAttribute(Handle, DWMWINDOWATTRIBUTE.DWMWA_USE_IMMERSIVE_DARK_MODE, &dark, sizeof(int));
        _ = PInvoke.DwmSetWindowAttribute(Handle, DWMWINDOWATTRIBUTE.DWMWA_CAPTION_COLOR, &caption, (uint)sizeof(COLORREF));
        Redraw();
    }

    private void Redraw() => PInvoke.InvalidateRect(Handle, (RECT*)null, false);

    private void Paint()
    {
        _ = PInvoke.GetClientRect(Handle, out var client);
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
            _ = PInvoke.BitBlt(dc, 0, 0, size.Width, size.Height, _frame.Dc, 0, 0, ROP_CODE.SRCCOPY);
        }

        _ = PInvoke.EndPaint(Handle, paint);
        if (_view is { Viewport.IsGliding: true } || !AutoScrollSpeed.IsEmpty)
        {
            _ = PInvoke.DwmFlush(); // waits for the screen, so each of its frames gets one step
            Redraw();
        }

        _ = PInvoke.SetTimer(Handle, PauseTimer, PauseMilliseconds, null);
        _ = PInvoke.SetTimer(Handle, LongPauseTimer, LongPauseMilliseconds, null);
    }

    private void FreeMemory(nuint timer)
    {
        _ = PInvoke.KillTimer(Handle, timer); // painting starts it again
        if (timer == PauseTimer)
        {
            _frame?.Dispose();
            _frame = null;
            _view?.DropUnusedTiles();
        }
        else
        {
            _cache.DropUnused(_ => true);
            _view?.FreePictures();
        }
    }

    private void Compose(DibSurface frame)
    {
        var area = PageArea();
        if (_view is { } view)
        {
            view.Viewport.Glide(Now);
            AutoScroll(view.Viewport);
            view.Collect(); // before drawing, or a finished tile would be asked for again
            if (_selectionBar is { } selectionBar && !selectionBar.IsAt(view.Viewport))
            {
                _selectionBar = null;
            }

            var tipsFor = (SelectionBarBounds, view.Notice != null, _editing != null, StyledWidth?.Kind);
            if (tipsFor != _tipsFor)
            {
                _tipsFor = tipsFor;
                UpdateToolTips();
            }

            _ = UpdateHover();
            _cache.BeginFrame();
            var thumbnails = Sidebar?.Draw(frame, _palette, _settings.DarkPages, _hover.SidebarRow, _hover.Command, _drag == Drag.SidebarThumb, _text) ?? [];
            if (HasSidebar)
            {
                Viewer.Sidebar.DrawItems(frame, SidebarArea, _dpiScale, _palette, _settings.SidebarPanel, _hover.Command);
            }

            view.Draw(frame, area, _palette, _settings.DarkPages, _text, thumbnails);
            DrawScrollBars(frame, area, view.Viewport);
            DrawAddress(frame, area);
            DrawAutoScroll(frame, area);
            DrawAnnotating(frame, area, view);
            if (view.NeedsPassword)
            {
                DrawPasswordField(frame, view);
            }
            else if (view.Error != null)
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
        var search = IsSearching ? new SearchState(_view?.Text.Results?.Summary ?? string.Empty, _matchCase) : null;
        if (ShowsBar)
        {
            var state = new TopBarState(_view?.PageText ?? string.Empty, zoom, viewport?.Zoom.Mode ?? ZoomMode.Custom, _settings.DarkPages, ShowsAnnotateBar, HasSidebar, _showsOptions, search, _hover.Command);
            TopBar.Draw(frame, Bar, _dpiScale, _palette, state, _text);
        }

        if (ShowsAnnotateBar)
        {
            AnnotateBar.Draw(frame, AnnotateRow, _dpiScale, _palette, AnnotateState, _text);
        }

        var hasBars = ShowsBar || ShowsAnnotateBar;
        if (hasBars)
        {
            var line = Math.Max(1, (int)_dpiScale);
            frame.Fill(new Rectangle(0, AnnotateRow.Bottom - line, frame.Size.Width, line), _palette.Line);
        }

        if (!_isFullScreen)
        {
            var titles = _tabs.ConvertAll(t => (t.Annotations.CanSave ? "\u25CF " : string.Empty) + Path.GetFileName(t.Path));
            TitleBar.Draw(frame, _dpiScale, _palette, new TitleBarState(titles, ActiveTab, IsMaximized, !_settings.ShowToolbar, hasBars, _hover.Command, _hover.Tab), _text);
        }

        if (OptionsBounds is { } options)
        {
            OptionsPanel.Draw(frame, options, _dpiScale, _palette, _settings, _hover.Command, _text);
        }

        _ = PInvoke.GdiFlush();
    }

    private void DrawAddress(DibSurface frame, Rectangle area)
    {
        if (_hover.Address is not { } address)
        {
            return;
        }

        var padding = (int)(8 * _dpiScale);
        var height = _text.LineHeight + padding;
        var width = Math.Min(_text.Width(frame.Dc, address) + (2 * padding), area.Width);
        var box = new Rectangle(area.Left, area.Bottom - height, width, height);
        frame.Fill(box, _palette.Bar);
        box.Inflate(-padding, 0);
        _text.Draw(frame.Dc, address, box, _palette.Icon, DRAW_TEXT_FORMAT.DT_LEFT);
    }

    private void DrawScrollBars(DibSurface frame, Rectangle area, Viewport viewport)
    {
        int thickness = (int)(6 * _dpiScale), inset = (int)(3 * _dpiScale);
        if (VerticalBar(viewport) is { Needed: true } vertical)
        {
            frame.Fill(new Rectangle(area.Right - inset - thickness, area.Top + vertical.ThumbStart, thickness, vertical.ThumbLength),
                _drag == Drag.VerticalThumb ? _palette.Muted : _palette.Thumb);
        }

        if (HorizontalBar(viewport) is { Needed: true } horizontal)
        {
            frame.Fill(new Rectangle(area.Left + horizontal.ThumbStart, area.Bottom - inset - thickness, horizontal.ThumbLength, thickness),
                _drag == Drag.HorizontalThumb ? _palette.Muted : _palette.Thumb);
        }
    }

    // Wider than the drawn thumb, so it is easy to hit.
    private int ThumbArea => (int)(14 * _dpiScale);

    private int MinThumb => (int)(32 * _dpiScale);

    private ScrollBar VerticalBar(Viewport viewport) =>
        new(viewport.Size.Height, viewport.Size.Height, viewport.IsEmpty || !_settings.ShowScrollBars ? 0 : viewport.Layout.Height, viewport.Y, MinThumb);

    private ScrollBar HorizontalBar(Viewport viewport) => new(viewport.Size.Width, viewport.Size.Width, _settings.ShowScrollBars ? viewport.Layout.Width : 0, viewport.X, MinThumb);

    private Size ClientSize
    {
        get
        {
            _ = PInvoke.GetClientRect(Handle, out var client);
            return new Size(client.Width, client.Height);
        }
    }

    public Rectangle PageArea()
    {
        var client = ClientSize;
        return Rectangle.FromLTRB(SidebarArea.Right, Math.Min(AnnotateRow.Bottom, client.Height), client.Width, client.Height);
    }

    private static Point ClientPoint(LPARAM lParam) => new((short)(lParam.Value & 0xFFFF), (short)((lParam.Value >> 16) & 0xFFFF));

    private Point ScreenPoint(LPARAM lParam)
    {
        var point = ClientPoint(lParam);
        _ = PInvoke.ScreenToClient(Handle, &point);
        return point;
    }

    private bool IsDown(int key) => _actions.IsKeyDown(key);
}