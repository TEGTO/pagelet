using Pagelet.Native;
using System.Drawing;
using Windows.Win32.Graphics.Gdi;

namespace Pagelet.Viewer;

// The text of a note on a sheet in its colour, with the author on top. Light in the dark theme too, like the notes on the page.
internal static class NoteCard
{
    public const int Width = 280;
    public const int Height = 170;
    private const int Head = 28;
    private const int Padding = 10;
    private const uint Ink = 0xFF202020;
    private const uint White = 0xFFFFFFFF;

    // For the box the text is typed into.
    public static Palette On(Palette palette, uint color) => palette with { Icon = Ink, Field = Paper(color) };

    public static Rectangle Body(Rectangle card, float dpiScale)
    {
        var (padding, head) = ((int)(Padding * dpiScale), (int)(Head * dpiScale));
        return Rectangle.FromLTRB(card.Left + padding, card.Top + head + (padding / 2), card.Right - padding, card.Bottom - (padding / 2));
    }

    public static Rectangle Close(Rectangle card, float dpiScale)
    {
        var head = (int)(Head * dpiScale);
        return new Rectangle(card.Right - head, card.Top, head, head);
    }

    // Large enough for all of the text, if it may be.
    public static Size SizeFor(string text, string author, HDC dc, Size most, float dpiScale, TextPainter painter)
    {
        var around = new Rectangle(0, 0, most.Width, most.Height);
        var body = Body(around, dpiScale);
        var needed = painter.Measure(text, Math.Max(1, Math.Min((int)(Width * dpiScale), most.Width) - (most.Width - body.Width)));
        return new Size(
            Math.Min(Math.Max(needed.Width, painter.Width(dc, author)) + (most.Width - body.Width), most.Width),
            Math.Min(needed.Height + (most.Height - body.Height), most.Height));
    }

    public static void Draw(DibSurface frame, Rectangle clip, Rectangle card, uint color, string author, float dpiScale, TextPainter painter)
    {
        frame.Fill(Rectangle.Intersect(card, clip), Strokes.Mix(color, Ink, 90));
        var inner = Rectangle.Inflate(card, -1, -1);
        frame.Fill(Rectangle.Intersect(inner, clip), Paper(color));
        var head = inner with { Height = (int)(Head * dpiScale) - 1 };
        frame.Fill(Rectangle.Intersect(head, clip), Strokes.Mix(White, color, 130));
        var name = Rectangle.FromLTRB(card.Left + (int)(Padding * dpiScale), head.Top, card.Right - (int)(Padding * dpiScale), head.Bottom);
        painter.Draw(frame.Dc, author, name, Ink, DRAW_TEXT_FORMAT.DT_LEFT);
    }

    public static void DrawClose(DibSurface frame, Rectangle clip, Rectangle card, float dpiScale, bool isHovered) =>
        Icons.Draw(ViewCommand.CloseNote, frame.Pixels(), frame.Size.Width, clip, Close(card, dpiScale), dpiScale * 0.8f, isHovered ? Palette.CloseHover : Ink);

    // On the page, beside something that has a note.
    public static void DrawMark(DibSurface frame, Rectangle clip, Rectangle mark, uint color)
    {
        var line = Math.Max(1, mark.Width / 12);
        frame.Fill(Rectangle.Intersect(mark, clip), Ink);
        frame.Fill(Rectangle.Intersect(Rectangle.Inflate(mark, -line, -line), clip), Strokes.Mix(White, color, 170));
        for (var i = 1; i <= 2; i++)
        {
            frame.Fill(Rectangle.Intersect(new Rectangle(mark.X + (3 * line), mark.Y + (mark.Height * i / 3), mark.Width - (6 * line), line), clip), Ink);
        }
    }

    private static uint Paper(uint color) => Strokes.Mix(White, color, 60);
}