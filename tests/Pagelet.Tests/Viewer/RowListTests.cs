using Pagelet.Viewer;

namespace Pagelet.Tests.Viewer;

public sealed class RowListTests
{
    private RowList _rows = null!;

    [SetUp]
    public void SetUp()
    {
        _rows = new RowList();
        _rows.Layout(count: 100, rowHeight: 20, view: 90);
    }

    [Test]
    public void Visible_ScrolledHalfARow_IncludesBothPartlyVisibleRows()
    {
        _rows.ScrollTo(30);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_rows.Visible, Is.EqualTo((1, 5)));
            Assert.That(_rows.Top(1), Is.EqualTo(-10));
            Assert.That(_rows.RowAt(10), Is.EqualTo(2));
            Assert.That(_rows.RowAt(-1), Is.Null);
        }
    }

    [Test]
    public void RowAt_BelowTheLastRow_IsNone()
    {
        _rows.Layout(count: 2, rowHeight: 20, view: 90);

        Assert.That(_rows.RowAt(41), Is.Null);
    }

    [Test]
    public void Follow_NewRowOffScreen_ShowsItButLeavesLaterScrollingAlone()
    {
        _rows.Follow(50);
        var (first, last) = _rows.Visible;
        _rows.ScrollTo(0);
        _rows.Follow(50);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first, Is.LessThan(50));
            Assert.That(last, Is.GreaterThan(50));
            Assert.That(_rows.Y, Is.Zero);
        }
    }

    [Test]
    public void Layout_OtherRowHeight_KeepsTheSameRowsInView()
    {
        _rows.ScrollTo(400);

        _rows.Layout(count: 100, rowHeight: 40, view: 90);

        Assert.That(_rows.Visible.First, Is.EqualTo(20));
    }
}