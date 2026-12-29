using Pagelet.Annotations;
using System.Drawing;

namespace Pagelet.Tests.Annotations;

public sealed class AnnotationTouchTests
{
    private static readonly RectangleF Area = new(100, 100, 100, 50);

    [TestCase(nameof(AnnotationKind.Rectangle), 102, 120, true)]
    [TestCase(nameof(AnnotationKind.Rectangle), 150, 125, false)]
    [TestCase(nameof(AnnotationKind.FilledRectangle), 150, 125, true)]
    [TestCase(nameof(AnnotationKind.Note), 150, 125, true)]
    [TestCase(nameof(AnnotationKind.Note), 99, 125, false)]
    [TestCase(nameof(AnnotationKind.Arrow), 151, 122, true)]
    [TestCase(nameof(AnnotationKind.Arrow), 190, 110, false)]
    [TestCase(nameof(AnnotationKind.Pen), 97, 98, true)]
    [TestCase(nameof(AnnotationKind.Highlight), 190, 110, true)]
    [TestCase(nameof(AnnotationKind.Highlight), 190, 160, false)]
    public void Touches_PointNearEachKind_TellsWhetherItIsHit(string kind, float x, float y, bool expected)
    {
        var annotation = new Annotation(1, 0, Enum.Parse<AnnotationKind>(kind), Area, 0, 2, [[new(100, 100), new(200, 150)]], string.Empty);

        Assert.That(annotation.Touches(new PointF(x, y), 3), Is.EqualTo(expected));
    }

    [Test]
    public void Touches_PenWithOneRepeatedPoint_IsHitThere()
    {
        var annotation = new Annotation(1, 0, AnnotationKind.Pen, Area, 0, 2, [[new(100, 100), new(100, 100)]], string.Empty);

        Assert.That(annotation.Touches(new PointF(101, 101), 3), Is.True);
    }

    [Test]
    public void Finished_RectangleDrawnBackwards_HasItsCornersInOrder()
    {
        var draft = new Draft(new Tool(AnnotationKind.Rectangle, new ToolStyle(ToolStyles.Red, 2)), 3, new PointF(200, 150), 1);
        draft.MoveTo(new PointF(100, 100));

        var finished = draft.Finished();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(finished.Points, Is.EqualTo(new PointF[] { new(100, 100), new(200, 150) }));
            Assert.That((finished.Page, finished.Width), Is.EqualTo((3, 2f)));
        }
    }
}