using System.Drawing;

namespace Pagelet.Viewer;

// Polylines on a 16 x 16 grid.
internal static class Icons
{
    private const float Side = 16;
    private const float LineWidth = 1.4f;

    private static readonly PointF[][] Minus = [[new(3.5f, 8), new(12.5f, 8)]];
    private static readonly PointF[][] Plus = [[new(3.5f, 8), new(12.5f, 8)], [new(8, 3.5f), new(8, 12.5f)]];

    private static readonly PointF[][] FitWidth =
    [
        [new(1.5f, 3), new(1.5f, 13)], [new(14.5f, 3), new(14.5f, 13)], [new(4, 8), new(12, 8)],
        [new(6, 6), new(4, 8), new(6, 10)], [new(10, 6), new(12, 8), new(10, 10)],
    ];

    private static readonly PointF[][] FitPage =
    [
        [new(3, 1.5f), new(13, 1.5f), new(13, 14.5f), new(3, 14.5f), new(3, 1.5f)],
        [new(8, 4), new(8, 12)], [new(6.3f, 5.7f), new(8, 4), new(9.7f, 5.7f)], [new(6.3f, 10.3f), new(8, 12), new(9.7f, 10.3f)],
    ];

    private static readonly PointF[][] RotateRight = [Arc(8, 8.5f, 5.5f, -30, -320), [new(12.9f, 1.9f), new(12.8f, 5.8f), new(8.9f, 5.7f)]];
    private static readonly PointF[][] RotateLeft = [.. RotateRight.Select(line => line.Select(p => new PointF(Side - p.X, p.Y)).ToArray())];

    // A crescent: the outer edge of one circle, closed by the edge of another shifted up and right.
    private static readonly PointF[][] Moon = [[.. Arc(7.5f, 8.5f, 6, -69, -312), .. Arc(11.1f, 4.9f, 4.4f, 42, 186)]];

    private static readonly PointF[][] Glass = [Arc(6.8f, 6.8f, 4.6f, 0, 360), [new(10.2f, 10.2f), new(14, 14)]];
    private static readonly PointF[][] Letters =
    [
        [new(1.5f, 12.5f), new(4.75f, 3.5f), new(8, 12.5f)], [new(2.7f, 9.5f), new(6.8f, 9.5f)], Arc(11.7f, 10, 2.5f, 0, 360), [new(14.2f, 7.3f), new(14.2f, 12.7f)],
    ];

    private static readonly PointF[][] Up = [[new(3.5f, 10.2f), new(8, 5.7f), new(12.5f, 10.2f)]];
    private static readonly PointF[][] Down = [[new(3.5f, 5.8f), new(8, 10.3f), new(12.5f, 5.8f)]];
    private static readonly PointF[][] Cross = [[new(4, 4), new(12, 12)], [new(12, 4), new(4, 12)]];
    private static readonly PointF[][] Sheets =
    [
        [new(5.5f, 5.5f), new(13.5f, 5.5f), new(13.5f, 14), new(5.5f, 14), new(5.5f, 5.5f)], [new(3.6f, 10.5f), new(2.5f, 10.5f), new(2.5f, 2), new(10.5f, 2), new(10.5f, 3.4f)],
    ];

    private static readonly PointF[][] Right = [[new(5.8f, 3.5f), new(10.3f, 8), new(5.8f, 12.5f)]];
    private static readonly PointF[][] SidePanel = [Box(1.5f, 2.5f, 13, 11), [new(6, 2.5f), new(6, 13.5f)]];
    private static readonly PointF[][] List =
    [
        [new(1.5f, 4), new(3, 4)], [new(5.5f, 4), new(14.5f, 4)], [new(3.5f, 8), new(5, 8)], [new(7.5f, 8), new(14.5f, 8)], [new(3.5f, 12), new(5, 12)], [new(7.5f, 12), new(14.5f, 12)],
    ];

    private static readonly PointF[][] Previews = [Box(2, 1.5f, 5, 5.5f), Box(9, 1.5f, 5, 5.5f), Box(2, 9, 5, 5.5f), Box(9, 9, 5, 5.5f)];
    private static readonly PointF[][] Square = [Box(3.5f, 3.5f, 9, 9)];
    private static readonly PointF[][] Squares = [Box(3.5f, 5.5f, 7, 7), [new(5.5f, 5.5f), new(5.5f, 3.5f), new(12.5f, 3.5f), new(12.5f, 10.5f), new(10.5f, 10.5f)]];

    private static readonly PointF[][] Sliders =
    [
        [new(1.5f, 5), new(8.3f, 5)], Arc(10.3f, 5, 2, 0, 360), [new(12.3f, 5), new(14.5f, 5)],
        [new(1.5f, 11), new(3.7f, 11)], Arc(5.7f, 11, 2, 0, 360), [new(7.7f, 11), new(14.5f, 11)],
    ];

    private static readonly PointF[][] TwoPages = [Box(1.5f, 2.5f, 6, 11), Box(8.5f, 2.5f, 6, 11)];
    private static readonly PointF[][] Ribbon = [[new(4, 2), new(12, 2), new(12, 14), new(8, 10.5f), new(4, 14), new(4, 2)]];
    private static readonly PointF[][] Pencil = [[new(2.5f, 13.5f), new(3.3f, 10.2f), new(11, 2.5f), new(13.5f, 5), new(5.8f, 12.7f), new(2.5f, 13.5f)], [new(9.3f, 4.2f), new(11.8f, 6.7f)]];
    private static readonly PointF[][] Marker = [[new(5, 7.5f), new(10, 1.5f), new(13, 4), new(8, 10), new(5, 10), new(5, 7.5f)], [new(5, 10), new(3.5f, 11.3f)], [new(2, 14), new(14, 14)]];
    private static readonly PointF[][] LetterU = [[new(4, 2), new(4, 7), .. Arc(8, 7, 4, 180, 0), new(12, 2)], [new(3, 14), new(13, 14)]];
    private static readonly PointF[][] LetterS = [[.. Arc(8, 4.9f, 2.9f, -20, -270), .. Arc(8, 10.7f, 2.9f, -90, 160)], [new(2, 7.8f), new(14, 7.8f)]];
    private static readonly PointF[][] Wave = [[new(4, 2), new(4, 5.5f), .. Arc(8, 5.5f, 4, 180, 0), new(12, 2)], [new(2, 14), new(4, 12), new(6, 14), new(8, 12), new(10, 14), new(12, 12), new(14, 14)]];
    private static readonly PointF[][] Sheet =
    [
        [new(2.5f, 2.5f), new(13.5f, 2.5f), new(13.5f, 9.5f), new(9.5f, 13.5f), new(2.5f, 13.5f), new(2.5f, 2.5f)], [new(13.5f, 9.5f), new(9.5f, 9.5f), new(9.5f, 13.5f)], [new(5, 5.8f), new(11, 5.8f)],
    ];

    private static readonly PointF[][] Scribble = [[.. Arc(5, 9, 3, 180, 360), .. Arc(11, 9, 3, 180, 0)]];
    private static readonly PointF[][] LetterT = [Box(1.5f, 2, 13, 12), [new(5, 5.2f), new(11, 5.2f)], [new(8, 5.2f), new(8, 11)]];
    private static readonly PointF[][] Oblong = [Box(1.5f, 3.5f, 13, 9)];
    private static readonly PointF[][] FilledOblong = [.. Oblong, .. Enumerable.Range(4, 8).Select(y => new PointF[] { new(2, y), new(14, y) })];
    private static readonly PointF[][] Pointer = [[new(3, 13), new(13, 3)], [new(7, 3), new(13, 3), new(13, 9)]];
    private static readonly PointF[][] Dots = [[new(4, 8), new(4.1f, 8)], [new(8, 8), new(8.1f, 8)], [new(12, 8), new(12.1f, 8)]];
    private static readonly PointF[][] Bin =
    [
        [new(2.5f, 4.5f), new(13.5f, 4.5f)], [new(6, 4.5f), new(6, 2.3f), new(10, 2.3f), new(10, 4.5f)], [new(4, 4.5f), new(4.8f, 14), new(11.2f, 14), new(12, 4.5f)],
    ];

    private static readonly PointF[][] UndoArrow = [[new(5.5f, 2.5f), new(2.5f, 5.5f), new(5.5f, 8.5f)], [new(2.5f, 5.5f), new(9.5f, 5.5f), .. Arc(9.5f, 9.3f, 3.8f, -90, 90), new(6, 13.1f)]];
    private static readonly PointF[][] RedoArrow = [.. UndoArrow.Select(line => line.Select(p => new PointF(Side - p.X, p.Y)).ToArray())];
    private static readonly PointF[][] Disk =
    [
        [new(2, 2), new(11, 2), new(14, 5), new(14, 14), new(2, 14), new(2, 2)], [new(5, 2), new(5, 6), new(10, 6), new(10, 2)], [new(4.5f, 14), new(4.5f, 9.5f), new(11.5f, 9.5f), new(11.5f, 14)],
    ];

    private static readonly Dictionary<ViewCommand, PointF[][]> Lines = new()
    {
        [ViewCommand.ZoomOut] = Minus,
        [ViewCommand.ZoomIn] = Plus,
        [ViewCommand.FitWidth] = FitWidth,
        [ViewCommand.FitPage] = FitPage,
        [ViewCommand.ViewMode] = TwoPages,
        [ViewCommand.RotateLeft] = RotateLeft,
        [ViewCommand.RotateRight] = RotateRight,
        [ViewCommand.DarkPages] = Moon,
        [ViewCommand.Find] = Glass,
        [ViewCommand.MatchCase] = Letters,
        [ViewCommand.PreviousPage] = Up,
        [ViewCommand.NextPage] = Down,
        [ViewCommand.FindPrevious] = Up,
        [ViewCommand.FindNext] = Down,
        [ViewCommand.CloseFind] = Cross,
        [ViewCommand.Copy] = Sheets,
        [ViewCommand.Open] = Plus,
        [ViewCommand.CloseTab] = Cross,
        [ViewCommand.CloseNotice] = Cross,
        [ViewCommand.CloseNote] = Cross,
        [ViewCommand.ToggleSidebar] = SidePanel,
        [ViewCommand.ShowContents] = List,
        [ViewCommand.ShowThumbnails] = Previews,
        [ViewCommand.ShowBookmarks] = Ribbon,
        [ViewCommand.RenameBookmark] = Pencil,
        [ViewCommand.ShowNotes] = Sheet,
        [ViewCommand.Annotate] = Pencil,
        [ViewCommand.Highlight] = Marker,
        [ViewCommand.Underline] = LetterU,
        [ViewCommand.StrikeOut] = LetterS,
        [ViewCommand.Squiggly] = Wave,
        [ViewCommand.Note] = Sheet,
        [ViewCommand.Pen] = Scribble,
        [ViewCommand.TextBox] = LetterT,
        [ViewCommand.Rectangle] = Oblong,
        [ViewCommand.FilledRectangle] = FilledOblong,
        [ViewCommand.Arrow] = Pointer,
        [ViewCommand.CustomColor] = Dots,
        [ViewCommand.Thinner] = Minus,
        [ViewCommand.Thicker] = Plus,
        [ViewCommand.EditNote] = Sheet,
        [ViewCommand.Delete] = Bin,
        [ViewCommand.DiscardChanges] = Bin,
        [ViewCommand.Undo] = UndoArrow,
        [ViewCommand.Redo] = RedoArrow,
        [ViewCommand.Save] = Disk,
        [ViewCommand.Minimize] = Minus,
        [ViewCommand.Maximize] = Square,
        [ViewCommand.Restore] = Squares,
        [ViewCommand.CloseWindow] = Cross,
        [ViewCommand.Options] = Sliders,
    };

    public static void Draw(ViewCommand command, Span<uint> pixels, int stride, Rectangle clip, Rectangle button, float dpiScale, uint color) =>
        Draw(Lines[command], pixels, stride, clip, button, dpiScale, color);

    // Beside a parent in the contents.
    public static void DrawChevron(bool open, Span<uint> pixels, int stride, Rectangle clip, Rectangle button, float dpiScale, uint color) =>
        Draw(open ? Down : Right, pixels, stride, clip, button, dpiScale, color);

    private static void Draw(PointF[][] lines, Span<uint> pixels, int stride, Rectangle clip, Rectangle button, float dpiScale, uint color)
    {
        var left = button.X + ((button.Width - (Side * dpiScale)) / 2);
        var top = button.Y + ((button.Height - (Side * dpiScale)) / 2);
        foreach (var line in lines)
        {
            var points = Array.ConvertAll(line, p => new PointF(left + (p.X * dpiScale), top + (p.Y * dpiScale)));
            Strokes.Draw(pixels, stride, clip, points, LineWidth * dpiScale, color);
        }
    }

    private static PointF[] Box(float x, float y, float width, float height) =>
        [new(x, y), new(x + width, y), new(x + width, y + height), new(x, y + height), new(x, y)];

    // Angles in degrees, clockwise from the right.
    private static PointF[] Arc(float x, float y, float radius, float from, float to)
    {
        const int Steps = 20;
        return [.. Enumerable.Range(0, Steps + 1).Select(i =>
        {
            var angle = (from + ((to - from) * i / Steps)) * MathF.PI / 180;
            return new PointF(x + (radius * MathF.Cos(angle)), y + (radius * MathF.Sin(angle)));
        })];
    }
}