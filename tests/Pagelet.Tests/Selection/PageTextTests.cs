using Pagelet.Selection;
using System.Drawing;

namespace Pagelet.Tests.Selection;

public sealed class PageTextTests
{
    [Test]
    public void Contains_BesideTheLine_IsNotText()
    {
        var text = LayInTenByTenBoxes("one two");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(text.Contains(new PointF(35, 5)), Is.True);
            Assert.That(text.Contains(new PointF(75, 5)), Is.False);
            Assert.That(text.Contains(new PointF(35, 11)), Is.False);
        }
    }

    [TestCase(31, 5, 3)]
    [TestCase(39, 5, 4)]
    [TestCase(500, 5, 7)]
    [TestCase(-5, -50, 0)]
    [TestCase(500, 18, 11)]
    public void CaretAt_AnyPoint_IsTheClosestGap(float x, float y, int expected) =>
        Assert.That(LayInTenByTenBoxes("one two\nabc").CaretAt(new PointF(x, y)), Is.EqualTo(expected));

    [Test]
    public void CaretAt_TextRunningDown_FollowsItsDirection()
    {
        var text = new PageText("ab\u2029", [new(0, 0, 10, 10), new(0, 10, 10, 10), default]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(text.CaretAt(new PointF(5, 12)), Is.EqualTo(1));
            Assert.That(text.CaretAt(new PointF(5, 18)), Is.EqualTo(2));
        }
    }

    [Test]
    public void EmptyPage_AnyQuestion_HasNothing()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(PageText.Empty.CaretAt(PointF.Empty), Is.Zero);
            Assert.That(PageText.Empty.WordAt(PointF.Empty).IsEmpty, Is.True);
            Assert.That(PageText.Empty.LineAt(PointF.Empty).IsEmpty, Is.True);
            Assert.That(PageText.Empty.Copy(new TextSpan(0, int.MaxValue)), Is.Empty);
        }
    }

    [TestCase("say don't, please", 65, "don't")]
    [TestCase("say don't, please", 95, ",")]
    [TestCase("number 42_a!", 85, "42_a")]
    [TestCase("last\nfirst", 5, "last")]
    public void WordAt_Letter_SelectsItsWholeWord(string page, float x, string expected)
    {
        var text = LayInTenByTenBoxes(page);

        Assert.That(text.Copy(text.WordAt(new PointF(x, 5))), Is.EqualTo(expected));
    }

    [Test]
    public void LineAt_SecondLine_SelectsOnlyThatLine()
    {
        var text = LayInTenByTenBoxes("one two\nthree\nfour");

        Assert.That(text.Copy(text.LineAt(new PointF(5, 25))), Is.EqualTo("three"));
    }

    [Test]
    public void Boxes_AcrossLines_GivesOnePerLine() =>
        Assert.That(LayInTenByTenBoxes("one two\nthree").Boxes(new TextSpan(4, 10)), Is.EqualTo([new RectangleF(40, 0, 30, 10), new RectangleF(0, 20, 20, 10)]));

    [Test]
    public void Boxes_SlantedLine_GivesOnePerLetter()
    {
        var text = new PageText("abc\u2029", [new(0, 0, 10, 10), new(20, 20, 10, 10), new(40, 40, 10, 10), default]);

        Assert.That(text.Boxes(new TextSpan(0, 3)).Count(), Is.EqualTo(3));
    }

    [TestCase("a long first line that\nwraps here\u2029", "a long first line that wraps here", TestName = "Copy_WrappedLine_IsJoined")]
    [TestCase("a word split as an exam-\nple of this\u2029", "a word split as an example of this", TestName = "Copy_HyphenAtLineEnd_JoinsTheWord")]
    [TestCase("a range from page 10-\n20 is not a word\u2029", "a range from page 10- 20 is not a word", TestName = "Copy_HyphenAfterDigit_Stays")]
    [TestCase("milk\neggs and a lot of bread\u2029", "milk\r\neggs and a lot of bread", TestName = "Copy_ShortLineOfAList_KeepsItsBreak")]
    [TestCase("one\u2029two\u2029", "one\r\ntwo", TestName = "Copy_Paragraphs_StayApart")]
    [TestCase("\u65E5\u672C\u8A9E\n\u6587\u5B57\u2029", "\u65E5\u672C\u8A9E\u6587\u5B57", TestName = "Copy_JapaneseWrap_GetsNoSpace")]
    public void Copy(string page, string expected) => Assert.That(LayInTenByTenBoxes(page).Copy(new TextSpan(0, int.MaxValue)), Is.EqualTo(expected));

    [Test]
    public void Copy_CellsOfATableRow_AreSeparatedByTabs()
    {
        var text = new PageText("a\u2029b\u2029", [new(0, 0, 10, 10), default, new(100, 0, 10, 10), default]);

        Assert.That(text.Copy(new TextSpan(0, int.MaxValue)), Is.EqualTo("a\tb"));
    }

    private static PageText LayInTenByTenBoxes(string letters)
    {
        if (!PageText.IsLineEnd(letters[^1]))
        {
            letters += PageText.ParagraphEnd;
        }

        var boxes = new RectangleF[letters.Length];
        int x = 0, y = 0;
        for (var i = 0; i < letters.Length; i++)
        {
            if (PageText.IsLineEnd(letters[i]))
            {
                (x, y) = (0, y + 20);
            }
            else
            {
                boxes[i] = new RectangleF(x, y, 10, 10);
                x += 10;
            }
        }

        return new PageText(letters, boxes);
    }
}