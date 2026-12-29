namespace Pagelet.Viewer;

internal enum ViewCommand
{
    Open,
    EditPage,
    ZoomOut,
    EditZoom,
    ZoomIn,
    FitWidth,
    FitPage,
    ActualSize,
    RotateLeft,
    RotateRight,
    DarkPages,
    LineUp,
    LineDown,
    ScrollLeft,
    ScrollRight,
    PageUp,
    PageDown,
    Start,
    End,
    Find,
    MatchCase,
    FindPrevious,
    FindNext,
    CloseFind,
    Copy,
    SelectAll,
    Cancel,
    Back,
    Forward,
    CloseTab,
    NextTab,
    PreviousTab,
    ToggleSidebar,
    ShowContents,
    ShowThumbnails,
    FullScreen,
    Minimize,
    Maximize,
    Restore,
    CloseWindow,
}

internal static class KeyMap
{
    private const int Shift = 0x100;
    private const int Ctrl = 0x200;
    private const int Alt = 0x400;

    // Virtual key codes; the numeric keypad has its own for digits, plus and minus.
    private static readonly Dictionary<int, ViewCommand> Keys = new()
    {
        [Ctrl | 'O'] = ViewCommand.Open,
        [Ctrl | 'G'] = ViewCommand.EditPage,
        [Ctrl | 0xBB] = ViewCommand.ZoomIn,
        [Ctrl | 0x6B] = ViewCommand.ZoomIn,
        [Ctrl | 0xBD] = ViewCommand.ZoomOut,
        [Ctrl | 0x6D] = ViewCommand.ZoomOut,
        [Ctrl | '0'] = ViewCommand.FitPage,
        [Ctrl | 0x60] = ViewCommand.FitPage,
        [Ctrl | '1'] = ViewCommand.ActualSize,
        [Ctrl | 0x61] = ViewCommand.ActualSize,
        [Ctrl | '2'] = ViewCommand.FitWidth,
        [Ctrl | 0x62] = ViewCommand.FitWidth,
        [Ctrl | Shift | 0xBB] = ViewCommand.RotateRight,
        [Ctrl | Shift | 0x6B] = ViewCommand.RotateRight,
        [Ctrl | Shift | 0xBD] = ViewCommand.RotateLeft,
        [Ctrl | Shift | 0x6D] = ViewCommand.RotateLeft,
        ['D'] = ViewCommand.DarkPages,
        [0x20] = ViewCommand.PageDown,
        [Shift | 0x20] = ViewCommand.PageUp,
        [0x21] = ViewCommand.PageUp,
        [0x22] = ViewCommand.PageDown,
        [0x23] = ViewCommand.End,
        [0x24] = ViewCommand.Start,
        [0x25] = ViewCommand.ScrollLeft,
        [0x26] = ViewCommand.LineUp,
        [0x27] = ViewCommand.ScrollRight,
        [0x28] = ViewCommand.LineDown,
        [Ctrl | 'F'] = ViewCommand.Find,
        [0x72] = ViewCommand.FindNext,
        [Shift | 0x72] = ViewCommand.FindPrevious,
        [Ctrl | 'C'] = ViewCommand.Copy,
        [Ctrl | 'A'] = ViewCommand.SelectAll,
        [0x1B] = ViewCommand.Cancel,
        [Alt | 0x25] = ViewCommand.Back,
        [Alt | 0x27] = ViewCommand.Forward,
        [Ctrl | 'W'] = ViewCommand.CloseTab,
        [Ctrl | 0x09] = ViewCommand.NextTab,
        [Ctrl | Shift | 0x09] = ViewCommand.PreviousTab,
        [0x78] = ViewCommand.ToggleSidebar,
        [0x7A] = ViewCommand.FullScreen,
    };

    public static ViewCommand? Find(int virtualKey, bool ctrl, bool shift, bool alt = false)
    {
        var key = virtualKey | (ctrl ? Ctrl : 0) | (shift ? Shift : 0) | (alt ? Alt : 0);
        return Keys.TryGetValue(key, out var command) ? command : null;
    }
}