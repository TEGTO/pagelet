using System.Drawing;
using Pagelet.Annotations;
using Pagelet.Native;
using Pagelet.Settings;
using Pagelet.Tests.Shared;
using Pagelet.Viewer;
using Windows.Win32.Foundation;

namespace Pagelet.Integration.Tests.Viewer;

public sealed partial class MainWindowTests
{
    private const uint WmContextMenu = 0x007B;
    private const uint WmMiddleUp = 0x0208;
    private const uint InvalidateAndUpdateNow = 0x0101;

    private string[] _menu = [];
    private string? _choice;

    [SetUp]
    public void ForgetMenu() => (_menu, _choice) = ([], null);

    [Test]
    public void Menu_OnThePage_RunsWhatWasChosen()
    {
        OpenArticle();

        Choose("Add bookmark", OnPage(0, 400, 300));
        PumpUntil(() => _window.View!.Bookmarks.Count == 1);
        Choose("None", OnPage(0, 400, 300));

        Assert.That(_menu, Is.EqualTo(["Remove bookmark", "Select page", "Show bookmarks", "Show scroll bars", "Full screen", "Save a copy"]));
    }

    [Test]
    public void Menu_FromTheKeyboard_Opens()
    {
        OpenArticle();

        SendMessageW(_window.Handle, WmContextMenu, _window.Handle, -1);

        Assert.That(_menu, Has.Member("Add bookmark"));
    }

    [Test]
    public void Menu_WithSelectedText_CopiesAndMarks()
    {
        OpenArticle();
        WithKey(VkControl, () => Key('A'));

        Choose("Copy", OnPage(0, 110, 188));
        PumpUntil(() => _copied != null);
        Choose("Highlight", OnPage(0, 110, 188));
        PumpUntil(() => Notes.HasChanges);

        Assert.That(_menu, Is.EqualTo(["Copy", "Highlight", "Underline", "Strike out", "Squiggly"]));
    }

    [Test]
    public void Menu_OnAnAnnotation_DeletesIt()
    {
        OpenArticle();
        AddRectangle();

        Choose("Delete", OnPage(0, 300, 330));

        Assert.That(() => PumpUntil(() => Notes.On(0).Length == 0), Throws.Nothing);
    }

    [Test]
    public void Menu_OnALink_OffersOnlyTheLink()
    {
        OpenArticle();

        Choose("None", OnPage(0, 90, 62));

        Assert.That(_menu, Is.EqualTo(["Go to linked page"]));
    }

    [Test]
    public void ViewMode_Facing_ShowsPagesInPairsAndIsSaved()
    {
        Open(TestPdf.WithPages(5));

        ChooseMode("Facing pages");
        Click(ViewCommand.NextPage);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_saved!.ViewMode, Is.EqualTo(ViewMode.FacingPages));
            Assert.That(Viewport.CurrentPage, Is.EqualTo(2));
            Assert.That(Viewport.Bounds(3).Left, Is.GreaterThan(Viewport.Bounds(2).Right));
            Assert.That(Viewport.ToPage(Viewport.Bounds(3).Location + new Size(5, 5)).Page, Is.EqualTo(3));
        }
    }

    [Test]
    public void ViewMode_NotContinuous_WheelTurnsToTheNextPage()
    {
        Open(TestPdf.WithPages(3));
        Click(ViewCommand.FitPage);
        ChooseMode("Continuous");
        var shown = new List<(int, int)>();

        for (var i = 0; i < 3; i++)
        {
            shown.Add(Viewport.VisiblePages);
            SendMessageW(_window.Handle, WmMouseWheel, -120 << 16, 0);
        }

        PumpUntil(() => _window.View!.IsSettled);
        SendMessageW(_window.Handle, WmMouseWheel, 120 << 16, 0);
        shown.Add(Viewport.VisiblePages);

        Assert.That(shown, Is.EqualTo([(0, 0), (1, 1), (2, 2), (1, 1)]));
    }

    [Test]
    public void AnnotationTools_Opened_KeepTheZoomAtFitPage()
    {
        Open(TestPdf.WithPages(3));
        Click(ViewCommand.FitPage);
        var (factor, height) = (Viewport.CurrentFactor, Viewport.Size.Height);

        Click(ViewCommand.Annotate);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Viewport.CurrentFactor, Is.EqualTo(factor));
            Assert.That(Viewport.Size.Height, Is.LessThan(height));
        }
    }

    [Test]
    public void Menu_SelectPage_SelectsTheClickedPageOnly()
    {
        OpenArticle();

        Choose("Select page", OnPage(0, 400, 300));

        var selection = _window.View!.Text.Selection!;
        Assert.That((selection.Start.Page, selection.End.Page, selection.IsEmpty), Is.EqualTo((0, 0, false)));
    }

    [Test]
    public void Menu_ShowBookmarksAndScrollBars_SwitchThem()
    {
        OpenArticle();

        Choose("Show scroll bars", OnPage(0, 400, 300));
        Choose("Show bookmarks", OnPage(0, 400, 300));
        var shown = _saved!;
        Choose("Show bookmarks", OnPage(0, 400, 300));

        using (Assert.EnterMultipleScope())
        {
            Assert.That((shown.ShowScrollBars, shown.ShowSidebar, shown.SidebarPanel), Is.EqualTo((false, true, SidebarPanel.Bookmarks)));
            Assert.That(_saved!.ShowSidebar, Is.False);
        }
    }

    [Test]
    public void Author_TypedInTheOptions_IsWrittenIntoTheNextAnnotation()
    {
        OpenArticle();
        Click(ViewCommand.Options);

        Click(ViewCommand.EditAuthor);
        Type(" Ann Example ");
        Click(ViewCommand.Options);
        AddRectangle();

        Assert.That((_saved!.Author, Notes.On(0)[0].Author), Is.EqualTo(("Ann Example", "Ann Example")));
    }

    [Test]
    public void AnnotationTools_Opened_TakeThePen()
    {
        OpenArticle();

        Click(ViewCommand.Annotate);
        var opened = _window.ActiveTool;
        Click(ViewCommand.Annotate);

        Assert.That((opened, _window.ActiveTool), Is.EqualTo(((AnnotationKind?)AnnotationKind.Pen, (AnnotationKind?)null)));
    }

    [Test]
    public void Rectangle_DraggedAtItsCorner_ChangesSizeAndStaysSelected()
    {
        OpenArticle();
        AddRectangle();
        Drag(OnPage(0, 300, 330), OnPage(0, 300, 330));

        var corner = OnPage(0, 400, 360) + new Size(3, 3);
        var shape = ShapeAt(corner);
        Drag(corner, OnPage(0, 450, 420) + new Size(3, 3));
        PumpUntil(() => Notes.On(0)[0].Area.Width > 120);

        var area = Notes.On(0)[0].Area;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(shape, Is.EqualTo(PointerShape.ResizeFalling));
            Assert.That((area.Left, area.Top, area.Right, area.Bottom), Is.EqualTo((300f, 300f, 450f, 420f)).Using<(float, float, float, float)>((a, b) =>
                Math.Abs(a.Item1 - b.Item1) < 3 && Math.Abs(a.Item2 - b.Item2) < 3 && Math.Abs(a.Item3 - b.Item3) < 3 && Math.Abs(a.Item4 - b.Item4) < 3));
            Assert.That(Notes.Selected, Is.Not.Null);
        }
    }

    [Test]
    public void MiddleButton_Click_ScrollsFasterFurtherAwayUntilTheNextClick()
    {
        Open(TestPdf.WithPages(200));
        var from = OnPage(0, 300, 100);

        MiddleClick(from);
        var near = MovedIn200Milliseconds(40);
        var far = MovedIn200Milliseconds(300);
        SendMessageW(_window.Handle, WmLeftDown, 1, At(from));
        SendMessageW(_window.Handle, WmLeftUp, 0, At(from));
        var after = MovedIn200Milliseconds(300);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(near, Is.Positive);
            Assert.That(far, Is.GreaterThan(near * 3));
            Assert.That(after, Is.Zero);
        }

        double MovedIn200Milliseconds(int distance)
        {
            var (start, clock) = (Viewport.Y, System.Diagnostics.Stopwatch.StartNew());
            while (clock.ElapsedMilliseconds < 200)
            {
                SendMessageW(_window.Handle, WmMouseMove, 0, At(from + new Size(0, distance)));
                RedrawWindow(_window.Handle, 0, 0, InvalidateAndUpdateNow);
            }

            return Viewport.Y - start;
        }
    }

    [Test]
    public void MiddleButton_HeldAndReleasedElsewhere_Stops()
    {
        Open(TestPdf.WithPages(50));
        var from = OnPage(0, 300, 100);

        SendMessageW(_window.Handle, WmMiddleDown, 0, At(from));
        SendMessageW(_window.Handle, WmMouseMove, 0, At(from + new Size(0, 200)));
        var during = _window.Shape;
        SendMessageW(_window.Handle, WmMiddleUp, 0, At(from + new Size(0, 200)));

        Assert.That((during, ShapeAt(from) == PointerShape.Move), Is.EqualTo((PointerShape.Move, false)));
    }

    private void MiddleClick(Point at)
    {
        SendMessageW(_window.Handle, WmMiddleDown, 0, At(at));
        SendMessageW(_window.Handle, WmMiddleUp, 0, At(at));
    }

    private void ChooseMode(string mode)
    {
        _choice = mode;
        Click(ViewCommand.ViewMode);
    }

    [Test]
    public void Menu_OutsideThePagesOrWithoutAPdf_StaysClosed()
    {
        _window.Show();
        SendMessageW(_window.Handle, WmContextMenu, _window.Handle, AtScreen(new Point(300, 300)));
        OpenArticle();
        SendMessageW(_window.Handle, WmContextMenu, _window.Handle, AtScreen(new Point(5, 5)));

        Assert.That(_menu, Is.Empty);
    }

    [Test]
    public void DarkMode_OnAndOff_SwitchesTheThemeWhichCanStillBeChanged()
    {
        OpenArticle();
        var seen = new List<(bool, Theme)>();

        Click(ViewCommand.DarkPages);
        seen.Add((_saved!.DarkPages, _saved.Theme));
        Click(ViewCommand.Options);
        Click(ViewCommand.LightTheme);
        seen.Add((_saved!.DarkPages, _saved.Theme));
        Key((int)VkEscape);
        Click(ViewCommand.DarkPages);
        seen.Add((_saved!.DarkPages, _saved.Theme));

        Assert.That(seen, Is.EqualTo([(true, Theme.Dark), (true, Theme.Light), (false, Theme.Light)]));
    }

    [Test]
    public void Wheel_Smooth_ReachesTheSamePlaceOverSeveralFrames()
    {
        Open(TestPdf.WithPages(5));
        SendMessageW(_window.Handle, WmMouseWheel, -120 << 16, 0);
        var step = Viewport.Y;
        Viewport.ScrollTo(0, 0);
        Click(ViewCommand.Options);
        Click(ViewCommand.ScrollSmoothly);
        Key((int)VkEscape);

        SendMessageW(_window.Handle, WmMouseWheel, -120 << 16, 0);
        var atOnce = Viewport.Y;
        PumpUntil(() => !Viewport.IsGliding);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_saved!.SmoothScrolling, Is.True);
            Assert.That(atOnce, Is.Zero);
            Assert.That(step, Is.Positive);
            Assert.That(Viewport.Y, Is.EqualTo(step));
        }
    }

    [Test]
    public void ZoomBox_DoubleClickThenTyping_ReplacesTheOldValue()
    {
        Open(TestPdf.WithPages(1));
        Click(ViewCommand.EditZoom);
        SendMessageW(Editor, WmLeftDown, 1, (5 << 16) | 20);
        SendMessageW(Editor, WmLeftUp, 0, (5 << 16) | 20);

        Type("80");
        SendMessageW(Editor, WmKeyDown, VkReturn, 0);

        Assert.That(Viewport.CurrentFactor, Is.EqualTo(0.8f).Within(0.001));
    }

    [Test]
    public void Notice_CloseButton_RemovesItOnly()
    {
        OpenArticle();
        _window.View!.Notice = "Not saved";

        Click(ViewCommand.CloseNotice);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_window.View!.Notice, Is.Null);
            Assert.That(_window.BarItems.Any(i => i.Command == ViewCommand.CloseNotice), Is.False);
        }
    }

    private void Choose(string item, Point at)
    {
        _choice = item;
        SendMessageW(_window.Handle, WmContextMenu, _window.Handle, AtScreen(at));
        Pump();
    }

    private MenuItem? PickFromMenu(HWND owner, Point at, IReadOnlyList<MenuItem?> items, bool isDark)
    {
        _menu = [.. items.OfType<MenuItem>().Select(i => i.Text)];
        return items.FirstOrDefault(i => i?.Text == _choice);
    }
}