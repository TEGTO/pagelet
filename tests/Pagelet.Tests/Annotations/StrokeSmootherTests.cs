using System.Drawing;
using Pagelet.Annotations;
using Pagelet.Viewer;

namespace Pagelet.Tests.Annotations;

public sealed class StrokeSmootherTests
{
    [TestCase(1f)]
    [TestCase(4f)]
    public void Points_ShakySlowLine_IsMuchStraighterThanTheInput(float scale)
    {
        var smoother = new StrokeSmoother(new PointF(0, 100 / scale), 10 / scale, scale);
        for (var x = 1; x <= 300; x++)
        {
            smoother.Add(new PointF(x / scale, (100 + (x % 4 < 2 ? 2 : -2)) / scale));
        }

        Assert.That(smoother.Points.Where(p => p.X * scale < 270).Max(p => MathF.Abs((p.Y * scale) - 100)), Is.LessThan(0.75f));
    }

    [Test]
    public void Points_FastCurve_HasNoVisibleCorners()
    {
        var smoother = new StrokeSmoother(new PointF(200, 100), 40, 1);
        for (var i = 1; i <= 12; i++)
        {
            smoother.Add(OnCircle(i * MathF.PI / 6));
        }

        var points = smoother.Points;
        var turns = Enumerable.Range(1, points.Length - 2).Select(i => Turn(points[i - 1], points[i], points[i + 1]));

        Assert.That(turns.Max(), Is.LessThan(12));
    }

    [Test]
    public void Points_PointerBarelyMoved_StillReachThePointer()
    {
        var smoother = new StrokeSmoother(new PointF(10, 10), 80, 1);

        smoother.Add(new PointF(12, 11));

        Assert.That(smoother.Points[^1], Is.EqualTo(new PointF(12, 11)));
    }

    [Test]
    public void Draft_PenLoopEndingWhereItBegan_IsAsLargeAsTheLoop()
    {
        var draft = new Draft(new Tool(AnnotationKind.Pen, new ToolStyle(ToolStyles.Red, 2)), 0, new PointF(200, 100), 1);
        for (var i = 1; i <= 60; i++)
        {
            draft.MoveTo(OnCircle(i * MathF.PI / 30));
        }

        Assert.That(draft.Box.Width, Is.EqualTo(200).Within(4));
    }

    [Test]
    public void Draw_LineOfManyShortPieces_LooksLikeOneLongPiece()
    {
        uint[] pieces = new uint[60 * 20], whole = new uint[60 * 20];
        var line = Enumerable.Range(0, 41).Select(i => new PointF(10 + i, 10.3f)).ToArray();

        Strokes.Draw(pieces, 60, new Rectangle(0, 0, 60, 20), line, 4, ToolStyles.Red);
        Strokes.Draw(whole, 60, new Rectangle(0, 0, 60, 20), [line[0], line[^1]], 4, ToolStyles.Red);

        Assert.That(pieces, Is.EqualTo(whole));
    }

    private static PointF OnCircle(float angle) => new(100 + (100 * MathF.Cos(angle)), 100 + (100 * MathF.Sin(angle)));

    private static float Turn(PointF a, PointF b, PointF c)
    {
        var turn = MathF.Abs(MathF.Atan2(c.Y - b.Y, c.X - b.X) - MathF.Atan2(b.Y - a.Y, b.X - a.X)) * 180 / MathF.PI;
        return MathF.Min(turn, 360 - turn);
    }
}