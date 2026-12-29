using Pagelet.Selection;

namespace Pagelet.Tests.Selection;

public sealed class TextSelectionTests
{
    private static readonly TextSelection Word = TextSelection.At(TextUnit.Word, 3, new TextSpan(10, 15));

    [Test]
    public void ExtendTo_EarlierWord_KeepsTheFirstWordSelected()
    {
        var selection = Word.ExtendTo(3, new TextSpan(2, 5));

        Assert.That(selection.On(3), Is.EqualTo(new TextSpan(2, 15)));
    }

    [Test]
    public void ExtendTo_BackAgain_ShrinksToTheAnchor()
    {
        var selection = Word.ExtendTo(5, new TextSpan(0, 3)).ExtendTo(3, new TextSpan(10, 15));

        Assert.That(selection, Is.EqualTo(Word));
    }

    [Test]
    public void On_SelectionOverThreePages_CoversTheMiddleOneWhole()
    {
        var selection = Word.ExtendTo(5, new TextSpan(1, 4));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(selection.On(2).IsEmpty, Is.True);
            Assert.That(selection.On(3), Is.EqualTo(new TextSpan(10, int.MaxValue)));
            Assert.That(selection.On(4), Is.EqualTo(new TextSpan(0, int.MaxValue)));
            Assert.That(selection.On(5), Is.EqualTo(new TextSpan(0, 4)));
            Assert.That(selection.On(6).IsEmpty, Is.True);
        }
    }

    [Test]
    public void At_GapBetweenLetters_IsEmpty() =>
        Assert.That(TextSelection.At(TextUnit.Letter, 0, new TextSpan(4, 4)).IsEmpty, Is.True);
}