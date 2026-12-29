using Pagelet.Settings;
using Pagelet.Tests.Shared;
using Pagelet.Viewer;
using System.Drawing;

namespace Pagelet.Integration.Tests.Viewer;

public sealed partial class MainWindowTests
{
    private string[] TabNames => [.. _window.Tabs.Select(t => Path.GetFileNameWithoutExtension(t.Path))];

    [TestCase("Close", "a c d")]
    [TestCase("Close others", "b")]
    [TestCase("Close tabs to the right", "a b")]
    [TestCase("Close all", "")]
    public void TabMenu_OnTheSecondOfFour_ClosesWhatItSays(string item, string left)
    {
        OpenFour();

        ChooseOnTab(item, 1);

        Assert.That(string.Join(' ', TabNames), Is.EqualTo(left));
    }

    [Test]
    public void TabMenu_OnlyOneTab_OffersOnlyWhatWouldDoSomething()
    {
        Open(TestPdf.WithPages(1));

        ChooseOnTab("None", 0);

        Assert.That(_menu, Is.EqualTo(["Close", "Close all"]));
    }

    [Test]
    public void TabMenu_CloseAllWithUnsavedChanges_StopsWhenCancelled()
    {
        OpenArticle();
        AddRectangle();
        Open(TestPdf.WithPages(1), "b.pdf");

        ChooseOnTab("Close all", 1);

        Assert.That((_asked.Count, string.Join(' ', TabNames)), Is.EqualTo((1, "a b")));
    }

    [Test]
    public void ReopenTab_AfterClosingAll_BringsThemBackWhereTheyWere()
    {
        OpenFour();
        ChooseOnTab("Close", 1);
        Press('T');
        var afterOne = TabNames;
        Press('W');
        var afterAll = TabNames;
        for (var i = 0; i < 5; i++)
        {
            Press('T');
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(afterOne, Is.EqualTo(["a", "b", "c", "d"]));
            Assert.That(afterAll, Is.Empty);
            Assert.That(TabNames, Is.EqualTo(["a", "b", "c", "d"]));
        }

        void Press(char key) => WithKey(VkControl, () => WithKey(VkShift, () => Key(key)));
    }

    [Test]
    public void Restore_TwoTabs_ReadsOnlyTheOneOnScreenUntilTheOtherIsChosen()
    {
        string[] paths = [_folder.Write("a.pdf", TestPdf.WithPages(2)), _folder.Write("b.pdf", TestPdf.WithPages(3))];
        _ = _window.Restore(new Session(paths, 1), null, null);
        ShowFile(paths[1]);
        var before = _window.Tabs[0].Viewport.IsEmpty;

        WithKey(VkControl, () => Key(0x21));
        PumpUntil(() => _window.View!.IsSettled);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(before, Is.True);
            Assert.That(TabNames, Is.EqualTo(["a", "b"]));
            Assert.That(_window.View!.PageText, Is.EqualTo("1 / 2"));
        }
    }

    [Test]
    public void CloseWindow_TabsOpen_KeepsThemForTheNextTimeUnlessSwitchedOff([Values] bool remember)
    {
        Open(TestPdf.WithPages(1));
        Open(TestPdf.WithPages(1), "b.pdf");
        Click(ViewCommand.Options);
        if (!remember)
        {
            Click(ViewCommand.ToggleRememberTabs);
        }

        _ = SendMessageW(_window.Handle, WmClose, 0, 0);

        Assert.That(Path.GetFileName(_session?.ActivePath), Is.EqualTo(remember ? "b.pdf" : null));
    }

    private void OpenFour()
    {
        foreach (var name in new[] { "a.pdf", "b.pdf", "c.pdf", "d.pdf" })
        {
            Open(TestPdf.WithPages(1), name);
        }
    }

    private void ChooseOnTab(string item, int tab)
    {
        var bounds = _window.TabItems[tab].Bounds;
        Choose(item, bounds.Location + new Size(20, bounds.Height / 2));
    }
}