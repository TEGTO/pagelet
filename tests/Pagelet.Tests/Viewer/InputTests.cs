using Pagelet.Viewer;
using System.Drawing;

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
    [TestCase('W', true, false, ViewCommand.CloseTab)]
    [TestCase(0x09, true, true, ViewCommand.PreviousTab)]
    [TestCase('T', true, true, ViewCommand.ReopenTab)]
    [TestCase('W', true, true, ViewCommand.CloseAllTabs)]
    [TestCase(0x7A, false, false, ViewCommand.FullScreen)]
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
    public void OptionsPanel_AnyWindow_KeepsItsButtonsApartAndInside(int width)
    {
        var panel = OptionsPanel.Bounds(new Rectangle(0, 36, width, 40), 1);
        var items = OptionsPanel.Items(panel, 1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(items.Select(i => panel.Contains(i.Bounds)), Is.All.True);
            Assert.That(items.SelectMany((a, i) => items.Skip(i + 1).Select(b => a.Bounds.IntersectsWith(b.Bounds))), Is.All.False);
        }
    }

    [TestCase(984, false)]
    [TestCase(1600, true)]
    public void TopBar_EnoughRoom_HasEveryButtonAndThePagesInTheMiddle(int width, bool searching)
    {
        var items = TopBar.Items(new Rectangle(0, 36, width, 40), 1, searching);
        var pages = items.Single(i => i.Command == ViewCommand.EditPage).Bounds;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(pages.Left + (pages.Width / 2), Is.EqualTo(width / 2).Within(1));
            Assert.That(items.Select(i => i.Command), Is.SupersetOf([ViewCommand.PreviousPage, ViewCommand.NextPage, ViewCommand.RotateRight, ViewCommand.Annotate, ViewCommand.DarkPages]));
        }
    }

    [TestCase(1000)]
    [TestCase(420)]
    public void TopBar_Searching_NeverOverlapsAndStaysInTheWindow(int width)
    {
        var items = TopBar.Items(new Rectangle(0, 36, width, 40), 1, searching: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(items.Zip(items.Skip(1), (a, b) => b.Bounds.Left - a.Bounds.Right), Is.All.GreaterThanOrEqualTo(0));
            Assert.That(items[^1].Bounds.Right, Is.LessThanOrEqualTo(width));
            Assert.That(items.Select(i => i.Command), Does.Contain(ViewCommand.CloseFind));
        }
    }

    [TestCase(1)]
    [TestCase(5)]
    [TestCase(60)]
    public void TitleBar_AnyNumberOfTabs_NeverReachesTheWindowButtons(int count)
    {
        var tabs = TitleBar.Tabs(800, 1, count, active: 0);
        var buttons = TitleBar.Buttons(800, 1, count, isMaximized: false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(tabs, Has.Count.EqualTo(count));
            Assert.That(tabs.Zip(tabs.Skip(1), (a, b) => b.Bounds.Left - a.Bounds.Right), Is.All.Zero);
            Assert.That(tabs[0].Bounds.Width, Is.InRange(1, 220));
            Assert.That(buttons[0].Bounds.Left, Is.EqualTo(tabs[^1].Bounds.Right));
            Assert.That(buttons[1].Bounds.Left - buttons[0].Bounds.Right, Is.GreaterThanOrEqualTo(39));
        }
    }

    [Test]
    public void TitleBar_NarrowTabs_OnlyTheActiveOneCanBeClosed()
    {
        var tabs = TitleBar.Tabs(800, 1, 12, active: 3);

        Assert.That(tabs.Select((t, i) => (t.Close != null, i)).Where(t => t.Item1).Select(t => t.i), Is.EqualTo([3]));
    }

    [TestCase("150%", 1.5f)]
    [TestCase(" 80 ", 0.8f)]
    [TestCase("%80", 0.8f)]
    [TestCase("62,5", 0.625f)]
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