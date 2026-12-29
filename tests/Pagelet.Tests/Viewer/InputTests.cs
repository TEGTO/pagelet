using Pagelet.Viewer;

namespace Pagelet.Tests.Viewer;

public sealed class InputTests
{
    [TestCase('D', false, false, ViewCommand.DarkPages)]
    [TestCase('O', true, false, ViewCommand.Open)]
    [TestCase(0xBB, true, false, ViewCommand.ZoomIn)]
    [TestCase(0xBB, true, true, ViewCommand.RotateRight)]
    [TestCase(0x20, false, true, ViewCommand.PageUp)]
    [TestCase('F', true, false, ViewCommand.Find)]
    [TestCase(0x72, false, true, ViewCommand.FindPrevious)]
    public void Find_KnownKey_ReturnsItsCommand(int key, bool ctrl, bool shift, object expected) =>
        Assert.That(KeyMap.Find(key, ctrl, shift), Is.EqualTo(expected));

    [Test]
    public void Find_SameKeyWithOtherModifiers_ReturnsNothing() =>
        Assert.That(KeyMap.Find('D', ctrl: true, shift: false), Is.Null);

    [Test]
    public void Find_AltWithArrow_GoesBackInsteadOfScrolling() =>
        Assert.That(KeyMap.Find(0x25, ctrl: false, shift: false, alt: true), Is.EqualTo(ViewCommand.Back));

    [TestCase(1000)]
    [TestCase(700)]
    [TestCase(420)]
    public void TopBar_Searching_NeverOverlapsAndStaysInTheWindow(int width)
    {
        var items = TopBar.Items(width, 1, searching: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(items.Zip(items.Skip(1), (a, b) => b.Bounds.Left - a.Bounds.Right), Is.All.GreaterThanOrEqualTo(0));
            Assert.That(items[^1].Bounds.Right, Is.LessThanOrEqualTo(width));
            Assert.That(items.Select(i => i.Command), Does.Contain(ViewCommand.CloseFind));
        }
    }

    [TestCase("150%", 1.5f)]
    [TestCase(" 80 ", 0.8f)]
    [TestCase("abc", null)]
    [TestCase("-5", null)]
    public void ParseZoom_TypedText_ReadsPercent(string text, float? expected) =>
        Assert.That(MainWindow.ParseZoom(text), Is.EqualTo(expected));

    [Test]
    public void ScrollBar_LongDocument_KeepsAThumbBigEnoughToGrab()
    {
        var bar = new ScrollBar(Track: 500, View: 500, Content: 1_000_000, Position: 999_500, MinThumb: 32);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(bar.ThumbLength, Is.EqualTo(32));
            Assert.That(bar.ThumbStart, Is.EqualTo(468));
            Assert.That(bar.PositionFor(468), Is.EqualTo(999_500));
            Assert.That(bar.PositionFor(-10), Is.Zero);
        }
    }

    [Test]
    public void ScrollBar_EverythingFits_IsNotNeeded() =>
        Assert.That(new ScrollBar(500, 500, 400, 0, 32).Needed, Is.False);
}