using Pagelet.Navigation;
using System.Drawing;

namespace Pagelet.Tests.Navigation;

public sealed class ContentsTreeTests
{
    private ContentsTree _tree = null!;

    [SetUp]
    public void SetUp() => _tree = new ContentsTree(
    [
        Entry(0, "One", 0, isOpen: true),
        Entry(1, "One.One", 1, y: 400),
        Entry(0, "Two", 3),
        Entry(1, "Two.One", 4, isOpen: true),
        Entry(2, "Two.One.One", 5),
        Entry(0, "Web", -1),
    ]);

    [Test]
    public void Rows_AtFirst_FollowWhatTheDocumentLeavesOpen() =>
        Assert.That(Titles(), Is.EqualTo(["One", "One.One", "Two", "Web"]));

    [Test]
    public void Toggle_ClosedParent_ShowsItsChildrenAndHidesThemAgain()
    {
        _tree.Toggle(2);
        var open = Titles();
        _tree.Toggle(2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(open, Is.EqualTo(["One", "One.One", "Two", "Two.One", "Two.One.One", "Web"]));
            Assert.That(Titles(), Is.EqualTo(["One", "One.One", "Two", "Web"]));
            Assert.That(_tree.IsOpen(0), Is.True);
            Assert.That(_tree.HasChildren(1), Is.False);
        }
    }

    [Test]
    public void SetOpen_WholeTreeOrOneSection_ReachesEveryLevel()
    {
        _tree.SetOpen(false);
        var closed = Titles();
        _tree.SetOpen(true, row: 1);
        var section = Titles();
        _tree.SetOpen(false, row: 1);
        var sectionClosed = Titles();
        _tree.SetOpen(true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(closed, Is.EqualTo(["One", "Two", "Web"]));
            Assert.That(section, Is.EqualTo(["One", "Two", "Two.One", "Two.One.One", "Web"]));
            Assert.That(sectionClosed, Is.EqualTo(closed));
            Assert.That(Titles(), Is.EqualTo(["One", "One.One", "Two", "Two.One", "Two.One.One", "Web"]));
        }
    }

    [TestCase(0, 0, "One")]
    [TestCase(1, 100, "One")]
    [TestCase(1, 399.5f, "One.One")]
    [TestCase(2, 0, "One.One")]
    [TestCase(5, 700, "Two")]
    public void RowAt_PlaceInTheDocument_IsItsSectionOrTheClosedParent(int page, float y, string title) =>
        Assert.That(_tree[_tree.RowAt(page, y)!.Value].Title, Is.EqualTo(title));

    [Test]
    public void RowAt_BeforeTheFirstSection_IsNone() =>
        Assert.That(new ContentsTree([Entry(0, "Late", 7)]).RowAt(3, 0), Is.Null);

    private static ContentsEntry Entry(int level, string title, int page, float y = 0, bool isOpen = false) => new(level, title, page, new PointF(0, y), isOpen);

    private IEnumerable<string> Titles() => [.. Enumerable.Range(0, _tree.RowCount).Select(r => _tree[r].Title)];
}