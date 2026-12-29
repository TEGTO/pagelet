using Pagelet.Native;
using Pagelet.Navigation;
using Pagelet.Saving;
using Pagelet.Search;
using Pagelet.Selection;
using Pagelet.Settings;
using Pagelet.Tests.Shared;
using Pagelet.Viewer;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;

namespace Pagelet.Integration.Tests.Viewer;

[Apartment(ApartmentState.STA)]
public sealed partial class MainWindowTests
{
    private const uint RgbMask = 0xFFFFFF;
    private const uint PickedColor = 0xFF123456;
    private const uint WmDestroy = 0x0002;
    private const uint WmQuit = 0x0012;
    private const uint WmKeyDown = 0x0100;
    private const uint WmChar = 0x0102;
    private const uint WmMouseMove = 0x0200;
    private const uint WmLeftDown = 0x0201;
    private const uint WmLeftUp = 0x0202;
    private const uint WmMouseWheel = 0x020A;
    private const uint WmSettingChange = 0x001A;
    private const uint WmDpiChanged = 0x02E0;
    private const nint VkReturn = 0x0D;
    private const nint VkEscape = 0x1B;
    private const int VkControl = 0x11;
    private const int MkControl = 0x8;
    private const int MkShift = 0x4;
    private const int VkShift = 0x10;
    private const int VkMenu = 0x12;
    private const uint WmSysKeyDown = 0x0104;
    private const uint WmSetCursor = 0x0020;
    private const uint WmMiddleDown = 0x0207;
    private const uint WmHitTest = 0x0084;
    private const uint WmFrameMouseMove = 0x00A0;
    private const uint WmFrameLeftDown = 0x00A1;
    private const uint WmFrameLeftUp = 0x00A2;
    private const uint WmFrameMouseLeave = 0x02A2;
    private const nint HtClient = 1;
    private const nint HtCaption = 2;
    private const nint HtMinButton = 8;
    private const nint HtMaxButton = 9;
    private const nint HtTop = 12;
    private const nint HtTopLeft = 13;
    private const nint HtClose = 20;
    private const uint FirstChild = 5;
    private const uint ClientOnlyFullContent = 3;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private TempFolder _folder = null!;
    private MainWindow _window = null!;
    private AppSettings? _saved;
    private Session? _session;
    private readonly List<string> _opened = [];
    private string? _copied;
    private readonly Dictionary<string, DocumentState> _states = [];
    private readonly List<string> _asked = [];
    private static readonly byte[] PressedKeys = new byte[256];

    private static readonly AppSettings Settings = new() { Theme = Theme.Dark, DefaultZoom = DefaultZoom.FitWidth, SmoothScrolling = false };

    private SaveChoice _answer;
    private ChangeStore _changes = null!;

    private Viewport Viewport => _window.View!.Viewport;

    private float DpiScale => GetDpiForWindow(_window.Handle) / 96f;

    [SetUp]
    public void SetUp()
    {
        _folder = new TempFolder();
        _saved = null;
        _copied = null;
        _opened.Clear();
        _states.Clear();
        _asked.Clear();
        _changes = new ChangeStore(ChangesPath);
        _answer = SaveChoice.Cancel;
        _window = NewWindow(Settings);
        _ = SetWindowPos(_window.Handle, 0, 0, 0, 800, 700, 0x0016);
    }

    private MainWindow NewWindow(AppSettings settings) =>
        new(settings, new WindowActions(s => _saved = s, _opened.Add, t => _copied = t, _states.GetValueOrDefault, Keep,
            (_, question, _) => { _asked.Add(question.Title); return _answer; }, (_, _) => CopyPath, (_, _) => PickedColor, PickFromMenu, _changes, s => _session = s, k => PressedKeys[k] != 0));

    [TearDown]
    public void TearDown()
    {
        _window.Dispose();
        _folder.Dispose();
    }

    [Test]
    public void Open_Pdf_ShowsItsNameAndFirstPage()
    {
        Open(TestPdf.WithPages(3));
        var title = new char[100];
        var length = GetWindowTextW(_window.Handle, title, title.Length);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(new string(title, 0, length), Is.EqualTo("a.pdf - Pagelet"));
            Assert.That(_window.View!.PageText, Is.EqualTo("1 / 3"));
            Assert.That(PagePixels().Count(p => p == 0xFFFFFF), Is.GreaterThan(100_000));
            Assert.That(PagePixels(), Has.Some.EqualTo(0u));
        }
    }

    [Test]
    public void Open_BrokenFile_ShowsTheReasonInTheWindow()
    {
        _window.Open(_folder.Write("a.pdf", [1, 2, 3]));
        _window.Show();
        PumpUntil(() => _window.View!.Error != null);

        Assert.That(PagePixels().Distinct().Count(), Is.GreaterThan(1));
    }

    [Test]
    public void Window_MadeTiny_StaysLargeEnoughToBeUsed()
    {
        _ = SetWindowPos(_window.Handle, 0, 0, 0, 100, 100, 0x0016);

        Assert.That(_window.PageArea().Width, Is.GreaterThan(600));
    }

    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    [TestCase(false, true)]
    public void Window_ClosedAndOpenedAgain_IsWhereItWas(bool isMaximized, bool isFullScreen)
    {
        _ = SetWindowPos(_window.Handle, 0, 90, 60, 900, 740, 0x0014);
        _ = ShowWindow(_window.Handle, isMaximized ? 3 : 1);
        if (isFullScreen)
        {
            Key(0x7A);
        }

        _window.Dispose();
        _window = NewWindow(_saved!);
        _window.Show();
        var wasMaximized = IsZoomed(_window.Handle);
        _ = ShowWindow(_window.Handle, 9);
        _ = GetWindowRect(_window.Handle, out var place);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(wasMaximized, Is.EqualTo(isMaximized));
            Assert.That((place.Left, place.Top, place.Right, place.Bottom), Is.EqualTo((90, 60, 990, 800)));
        }
    }

    [Test]
    public void Window_WasOnAScreenThatIsGone_IsOnOneThatIsThere()
    {
        _window.Dispose();
        _window = NewWindow(Settings with { Window = new WindowPlace(50_000, 50_000, 900, 740, IsMaximized: false) });
        _ = GetWindowRect(_window.Handle, out var place);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(place.Left, Is.LessThan(50_000));
            Assert.That(place.Top, Is.LessThan(50_000));
        }
    }

    [Test]
    public void Show_NothingOpen_ShowsAHint()
    {
        _window.Show();
        Pump();

        Assert.That(PagePixels().Distinct().Count(), Is.GreaterThan(1));
    }

    [Test]
    public void Wheel_Down_ScrollsAndLoadsTheNextPages()
    {
        Open(TestPdf.WithPages(5));

        for (var i = 0; i < 60; i++)
        {
            _ = SendMessageW(_window.Handle, WmMouseWheel, -120 << 16, 0);
        }

        PumpUntil(() => _window.View!.IsSettled);
        Assert.That(Viewport.CurrentPage, Is.GreaterThan(1));
    }

    [Test]
    public void Wheel_WithCtrl_Zooms()
    {
        Open(TestPdf.WithPages(1));
        var before = Viewport.CurrentFactor;

        _ = SendMessageW(_window.Handle, WmMouseWheel, (120 << 16) | MkControl, 0);

        PumpUntil(() => _window.View!.IsSettled);
        Assert.That(Viewport.CurrentFactor, Is.EqualTo(before * 1.2f).Within(0.01));
    }

    [Test]
    public void Zoom_BeforeTheSharpTilesArrive_ShowsTheOldOnesStretched()
    {
        Open(TestPdf.ForBenchmark(1));

        Viewport.ZoomBy(2, Point.Empty);
        using var frame = new DibSurface(Viewport.Size);
        using var text = new TextPainter(1);
        _window.View!.Draw(frame, new Rectangle(Point.Empty, frame.Size), Palette.Dark, darkPages: false, text, []);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_window.View!.IsSettled, Is.False);
            Assert.That(frame.Pixels().ToArray().Select(p => p & RgbMask), Has.Some.EqualTo(0xFF00FFu));
        }
    }

    [Test]
    public void Keys_EveryNavigationKey_MovesAsNamed()
    {
        Open(TestPdf.WithPages(9));

        Key(0x23);
        var end = Viewport.Y;
        Key(0x21);
        var pageUp = Viewport.Y;
        Key(0x24);
        var start = Viewport.Y;
        Key(0x28);
        var line = Viewport.Y;
        Key(0x26);
        Key(0x20);
        var space = Viewport.Y;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(end, Is.EqualTo(Viewport.Layout.Height - Viewport.Size.Height));
            Assert.That(pageUp, Is.EqualTo(end - (Viewport.Size.Height * 0.9)).Within(0.01));
            Assert.That(start, Is.Zero);
            Assert.That(line, Is.EqualTo(48 * DpiScale));
            Assert.That(space, Is.EqualTo(Viewport.Size.Height * 0.9).Within(0.01));
        }
    }

    [Test]
    public void Keys_ZoomedIn_ScrollSideways()
    {
        Open(TestPdf.WithPages(1));
        Click(ViewCommand.ZoomIn);
        Click(ViewCommand.ZoomIn);
        Key(0x27);
        var right = Viewport.X;
        Key(0x25);

        Assert.That(right, Is.GreaterThan(Viewport.X));
    }

    [Test]
    public void Buttons_EachOne_DoesWhatItSays()
    {
        Open(TestPdf.WithPages(3));
        var fitted = Viewport.CurrentFactor;

        Click(ViewCommand.ZoomIn);
        var bigger = Viewport.CurrentFactor;
        Click(ViewCommand.ZoomOut);
        Click(ViewCommand.ZoomOut);
        var smaller = Viewport.CurrentFactor;
        Click(ViewCommand.FitPage);
        Key(0x22);
        var nextPage = Viewport.CurrentPage;
        Click(ViewCommand.FitWidth);
        Click(ViewCommand.RotateLeft);
        var left = Viewport.Rotation;
        Click(ViewCommand.RotateRight);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(bigger, Is.GreaterThan(fitted));
            Assert.That(smaller, Is.LessThan(fitted));
            Assert.That(nextPage, Is.EqualTo(1));
            Assert.That(left, Is.EqualTo(270));
            Assert.That(Viewport.Rotation, Is.Zero);
            Assert.That(Viewport.Zoom.Mode, Is.EqualTo(ZoomMode.FitWidth));
        }
    }

    [Test]
    public void ActualSize_CtrlOne_IsOneHundredPercent()
    {
        Open(TestPdf.WithPages(1));

        WithKey(VkControl, () => Key('1'));

        Assert.That(Viewport.CurrentFactor, Is.EqualTo(1));
    }

    [Test]
    public void DarkPages_Toggled_DarkensPagesAndIsSaved()
    {
        Open(TestPdf.WithPages(1));

        Key('D');
        PumpUntil(() => _window.View!.IsSettled);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((_saved!.DarkPages, _saved.Theme), Is.EqualTo((true, Theme.Dark)));
            Assert.That(PagePixels(), Has.None.EqualTo(0xFFFFFFu));
        }
    }

    [Test]
    public void PageBox_NumberAndEnter_JumpsThere()
    {
        Open(TestPdf.WithPages(9));

        Click(ViewCommand.EditPage);
        Type("7");
        _ = SendMessageW(Editor, WmKeyDown, VkReturn, 0);

        Assert.That(Viewport.CurrentPage, Is.EqualTo(6));
    }

    [Test]
    public void PageButtons_DownDownUp_StepWholePages()
    {
        Open(TestPdf.WithPages(9));

        Click(ViewCommand.NextPage);
        Click(ViewCommand.NextPage);
        var third = (Viewport.CurrentPage, Viewport.Bounds(2).Top);
        Click(ViewCommand.PreviousPage);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(third, Is.EqualTo((2, Viewport.Layout.Margin)));
            Assert.That(Viewport.CurrentPage, Is.EqualTo(1));
        }
    }

    [Test]
    public void PageBox_LabelAndEnter_JumpsToThatPage()
    {
        Open(TestPdf.Mixed());
        PumpUntil(() => _window.View!.PageText == "i  (1 / 3)");

        Click(ViewCommand.EditPage);
        Type("ii");
        _ = SendMessageW(Editor, WmKeyDown, VkReturn, 0);

        Assert.That(Viewport.CurrentPage, Is.EqualTo(1));
    }

    [Test]
    public void PageBox_Escape_ChangesNothing()
    {
        Open(TestPdf.WithPages(9));

        Click(ViewCommand.EditPage);
        Type("7");
        _ = SendMessageW(Editor, WmKeyDown, VkEscape, 0);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Viewport.CurrentPage, Is.Zero);
            Assert.That(IsWindowVisible(Editor), Is.False);
        }
    }

    [Test]
    public void ZoomBox_PercentAndEnter_Zooms()
    {
        Open(TestPdf.WithPages(1));

        Click(ViewCommand.EditZoom);
        Type("250%");
        _ = SendMessageW(Editor, WmKeyDown, VkReturn, 0);

        Assert.That(Viewport.CurrentFactor, Is.EqualTo(2.5f).Within(0.001));
    }

    [Test]
    public void Press_BesideText_ShowsTheClosedHandAtOnce()
    {
        OpenArticle();
        var at = OnPage(0, 400, 300);

        _ = SendMessageW(_window.Handle, WmLeftDown, 1, At(at));
        var pressed = ShapeAt(at);
        _ = SendMessageW(_window.Handle, WmLeftUp, 0, At(at));

        Assert.That((pressed, ShapeAt(at)), Is.EqualTo((PointerShape.ClosedHand, PointerShape.Arrow)));
    }

    [Test]
    public void Drag_OnThePage_MovesItWithTheCursor()
    {
        Open(TestPdf.WithPages(5));

        Drag(new Point(300, 500), new Point(300, 200));

        Assert.That(Viewport.Y, Is.EqualTo(300));
    }

    [Test]
    public void Drag_ScrollThumbToTheBottom_ReachesTheEnd()
    {
        Open(TestPdf.WithPages(50));
        var x = Viewport.Size.Width - 3;
        var top = _window.PageArea().Top + 2;

        Drag(new Point(x, top), new Point(x, top + 2000));

        Assert.That(Viewport.CurrentPage, Is.EqualTo(49));
    }

    [Test]
    public void Drag_BottomThumb_ScrollsSideways()
    {
        Open(TestPdf.WithPages(1));
        Viewport.SetZoom(Zoom.Custom(4));
        var y = _window.PageArea().Top + Viewport.Size.Height - 3;

        Drag(new Point(1, y), new Point(3000, y));

        Assert.That(Viewport.X, Is.EqualTo(Viewport.Layout.Width - Viewport.Size.Width));
    }

    [Test]
    public void Drag_FromText_SelectsItAndCtrlCCopies()
    {
        OpenArticle();

        Drag(OnPage(0, 73, 188), OnPage(0, 200, 216));
        WithKey(VkControl, () => Key('C'));
        PumpUntil(() => _copied != null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Viewport.Y, Is.Zero);
            Assert.That(_copied, Does.StartWith("The quick brown fox").And.Contain("an example of a paragraph"));
            Assert.That(PagePixels().Distinct().Count(), Is.GreaterThan(3));
        }
    }

    [Test]
    public void Drag_FromText_WorksInEveryRotation([Values(90, 180, 270)] int rotation)
    {
        OpenArticle();
        Viewport.Rotate(rotation);
        Click(ViewCommand.FitPage);
        Key(0x22);
        PumpUntil(() => _window.View!.Text.IsRead(1) && _window.View.IsSettled);

        Drag(OnPage(1, 73, 202), OnPage(1, 200, 216));
        WithKey(VkControl, () => Key('C'));
        PumpUntil(() => _copied != null);

        Assert.That(_copied, Does.StartWith("ple of").Or.StartWith("le of"));
    }

    [Test]
    public void DoubleClick_Word_SelectsItAndTheToolbarCopies()
    {
        OpenArticle();
        var word = OnPage(0, 110, 188);

        Drag(word, word);
        Drag(word, word);
        var bar = _window.SelectionBarBounds!.Value;
        var button = new Point(bar.X + 5, bar.Y + 5);
        Drag(button, button);
        PumpUntil(() => _copied != null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_copied, Is.EqualTo("quick"));
            Assert.That(_window.SelectionBarBounds, Is.Null);
        }
    }

    [Test]
    public void TripleClick_ThenShiftClick_ExtendsByLines()
    {
        OpenArticle();
        var line = OnPage(0, 110, 188);

        Drag(line, line);
        Drag(line, line);
        Drag(line, line);
        var next = OnPage(0, 110, 202);
        _ = SendMessageW(_window.Handle, WmLeftDown, 1 | MkShift, At(next));
        _ = SendMessageW(_window.Handle, WmLeftUp, 0, At(next));
        WithKey(VkControl, () => Key('C'));
        PumpUntil(() => _copied != null);

        Assert.That(_copied, Is.EqualTo("The quick brown fox jumps over the lazy dog and reads an example of a paragraph that is wrapped over a few lines to be joined"));
    }

    [Test]
    public void SelectAll_LongDocument_CopiesPagesNeverShown()
    {
        Open(TestPdf.WithPages(30, "text"));

        WithKey(VkControl, () =>
        {
            Key('A');
            Key('C');
        });
        PumpUntil(() => _copied != null);

        Assert.That(_copied!.Split("\r\n"), Has.Length.EqualTo(60).And.Contain("Page 30"));
    }

    [Test]
    public void SelectionBar_ScrollEscapeOrClickElsewhere_TakesItAway()
    {
        OpenArticle();

        SelectWord();
        _ = SendMessageW(_window.Handle, WmMouseWheel, -120 << 16, 0);
        PumpUntil(() => _window.SelectionBarBounds == null);
        var afterScroll = _window.View!.Text.Selection;
        Viewport.ScrollTo(0, 0);

        SelectWord();
        Key((int)VkEscape);
        var afterEscape = (_window.SelectionBarBounds, _window.View.Text.Selection);

        SelectWord();
        Drag(OnPage(0, 400, 300), OnPage(0, 400, 300));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(afterScroll, Is.Not.Null);
            Assert.That(afterEscape, Is.EqualTo(((Rectangle?)null, (TextSelection?)null)));
            Assert.That(_window.SelectionBarBounds, Is.Null);
            Assert.That(_window.View.Text.Selection, Is.Null);
        }
    }

    [Test]
    public void Drag_HeldAtTheBottomEdge_KeepsScrollingAndSelecting()
    {
        OpenArticle();
        var bottom = new Point(300, _window.PageArea().Top + Viewport.Size.Height - 1);

        HoldUntil(OnPage(0, 73, 188), bottom, () => _window.View!.Text.Selection!.End.Page > 0);

        Assert.That(Viewport.Y, Is.GreaterThan(0));
    }

    [Test]
    public void Drag_HeldAtTheRightEdgeWhenZoomedIn_ScrollsSideways()
    {
        OpenArticle();
        Viewport.SetZoom(Zoom.Custom(3));
        Viewport.ScrollTo(0, 0);
        Viewport.Reveal(0, new RectangleF(73, 185, 5, 5));
        var start = Viewport.X;
        var right = new Point(Viewport.Size.Width - 1, OnPage(0, 73, 188).Y);

        HoldUntil(OnPage(0, 80, 188), right, () => Viewport.X > start + 50);

        Assert.That(_window.View!.Text.Selection!.IsEmpty, Is.False);
    }

    [Test]
    public void Pointer_OverEachKindOfPlace_ShowsWhatADragWouldDo()
    {
        OpenArticle();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ShapeAt(OnPage(0, 110, 188)), Is.EqualTo(PointerShape.Text));
            Assert.That(ShapeAt(OnPage(0, 400, 300)), Is.EqualTo(PointerShape.Arrow));
            Assert.That(ShapeAt(OnPage(0, 90, 62)), Is.EqualTo(PointerShape.Link));
            Assert.That(ShapeAt(OnPage(0, 160, 122)), Is.EqualTo(PointerShape.Arrow));
            Assert.That(ShapeAt(new Point(5, 5)), Is.EqualTo(PointerShape.Arrow));
            Assert.That(SendMessageW(_window.Handle, WmSetCursor, _window.Handle, 1), Is.EqualTo((nint)1));
        }
    }

    [Test]
    public void WebLink_HoverAndClick_ShowsTheAddressAndOpensIt()
    {
        OpenArticle();
        var link = OnPage(0, 90, 92);

        _ = ShapeAt(link);
        var address = _window.Address;
        Drag(link, link);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(address, Is.EqualTo("https://example.com/a"));
            Assert.That(_opened, Is.EqualTo(["https://example.com/a"]));
        }
    }

    [TestCase(122)]
    [TestCase(152)]
    public void LinkToAProgramOrFile_Clicked_DoesNothing(int y)
    {
        OpenArticle();

        Drag(OnPage(0, 160, y), OnPage(0, 160, y));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_opened, Is.Empty);
            Assert.That(Viewport.Y, Is.Zero);
        }
    }

    [Test]
    public void DocumentLink_Clicked_JumpsAndAltArrowsGoBackAndForward()
    {
        OpenArticle();
        var link = OnPage(0, 90, 62);

        Drag(link, link);
        var target = Viewport.Y;
        WithKey(VkMenu, () => SendMessageW(_window.Handle, WmSysKeyDown, 0x25, 0));
        var back = Viewport.Y;
        WithKey(VkMenu, () => SendMessageW(_window.Handle, WmSysKeyDown, 0x27, 0));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(target, Is.GreaterThan(Viewport.Layout[2].Top));
            Assert.That(back, Is.Zero);
            Assert.That(Viewport.Y, Is.EqualTo(target));
        }
    }

    [Test]
    public void Search_Typing_FindsStepsAndCloses()
    {
        Open(TestPdf.WithPages(30, "needle"));
        Viewport.GoTo(10);

        WithKey(VkControl, () => Key('F'));
        Type("NEEDLE");
        PumpUntil(() => Results is { IsComplete: true, Count: 30 });
        var first = Results!.Summary;
        _ = SendMessageW(Editor, WmKeyDown, VkReturn, 0);
        var next = Results!.Summary;
        Key(0x72);
        WithKey(VkShift, () => Key(0x72));
        WithKey(VkShift, () => SendMessageW(Editor, WmKeyDown, VkReturn, 0));
        var previous = Results!.Summary;
        _ = SendMessageW(Editor, WmKeyDown, VkEscape, 0);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first, Is.EqualTo("11 / 30"));
            Assert.That(next, Is.EqualTo("12 / 30"));
            Assert.That(previous, Is.EqualTo("11 / 30"));
            Assert.That(Viewport.CurrentPage, Is.EqualTo(10));
            Assert.That(Results, Is.Null);
            Assert.That(IsWindowVisible(Editor), Is.False);
        }
    }

    [Test]
    public void Search_MatchFarAway_ScrollsToItAndMarksIt()
    {
        OpenArticle();

        WithKey(VkControl, () => Key('F'));
        Type("two");
        PumpUntil(() => Results?.IsComplete == true);
        Click(ViewCommand.FindNext);
        PumpUntil(() => Results?.IsComplete == true && _window.View!.IsSettled && _window.View.Text.IsRead(2));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Results!.Summary, Is.EqualTo("2 / 2"));
            Assert.That(Viewport.VisiblePages.Last, Is.EqualTo(2));
            Assert.That(PagePixels().Count(p => p is not 0xFFFFFF && (p >> 16) == 0xFF && (p & 0xFF) < 0x90), Is.GreaterThan(100));
        }
    }

    [Test]
    public void Search_MatchCase_CountsOnlyExactLetters()
    {
        OpenArticle();
        Click(ViewCommand.Find);
        Type("Again");
        PumpUntil(() => Results?.IsComplete == true);
        var ignoring = Results!.Count;

        Click(ViewCommand.MatchCase);
        PumpUntil(() => Results?.IsComplete == true);
        var matching = Results!.Summary;
        Click(ViewCommand.CloseFind);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ignoring, Is.EqualTo(2));
            Assert.That(matching, Is.EqualTo("None"));
            Assert.That(Results, Is.Null);
        }
    }

    [Test]
    public void Search_TextDeleted_ClearsTheMatches()
    {
        OpenArticle();
        Click(ViewCommand.Find);
        Type("a");
        PumpUntil(() => Results?.IsComplete == true);

        _ = SendMessageW(Editor, WmChar, 0x08, 0);

        Assert.That(Results, Is.Null);
    }

    [Test]
    public void Open_SecondPdf_AddsATabAndClosingItReturnsToTheFirst()
    {
        Open(TestPdf.WithPages(3));
        var first = _window.View;
        Open(TestPdf.WithPages(5), "b.pdf");
        var second = _window.View!.PageText;

        WithKey(VkControl, () => Key('W'));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(second, Is.EqualTo("1 / 5"));
            Assert.That(_window.Tabs, Has.Count.EqualTo(1));
            Assert.That(_window.View, Is.SameAs(first));
        }
    }

    [Test]
    public void Open_PdfThatIsAlreadyOpen_SwitchesToItsTab()
    {
        Open(TestPdf.WithPages(3));
        var first = _window.View!;
        Open(TestPdf.WithPages(5), "b.pdf");

        _window.Open(first.Path.ToUpperInvariant());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_window.Tabs, Has.Count.EqualTo(2));
            Assert.That(_window.View, Is.SameAs(first));
        }
    }

    [Test]
    public void Open_FileThatFailedBefore_TriesAgainInTheSameTab()
    {
        _window.Open(_folder.Write("a.pdf", [1, 2, 3]));
        _window.Show();
        PumpUntil(() => _window.View!.Error != null);

        Open(TestPdf.WithPages(2));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_window.Tabs, Has.Count.EqualTo(1));
            Assert.That(_window.View!.PageText, Is.EqualTo("1 / 2"));
        }
    }

    [Test]
    public void Tabs_KeysAndClicks_SwitchAndClose()
    {
        Open(TestPdf.WithPages(1));
        Open(TestPdf.WithPages(2), "b.pdf");
        Open(TestPdf.WithPages(3), "c.pdf");

        WithKey(VkControl, () => Key(0x09));
        var wrapped = _window.View!.PageText;
        Drag(Center(_window.TabItems[1].Bounds), Center(_window.TabItems[1].Bounds));
        var clicked = _window.View!.PageText;
        Drag(Center(_window.TabItems[0].Close!.Value), Center(_window.TabItems[0].Close!.Value));
        var afterClose = _window.View!.PageText;
        _ = SendMessageW(_window.Handle, WmMiddleDown, 0, At(Center(_window.TabItems[0].Bounds)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(wrapped, Is.EqualTo("1 / 1"));
            Assert.That(clicked, Is.EqualTo("1 / 2"));
            Assert.That(afterClose, Is.EqualTo("1 / 2"));
            Assert.That(_window.Tabs, Has.Count.EqualTo(1));
            Assert.That(_window.View!.PageText, Is.EqualTo("1 / 3"));
        }
    }

    [Test]
    public void CloseTab_LastOne_ShowsTheHintAgain()
    {
        Open(TestPdf.WithPages(1));

        WithKey(VkControl, () => Key('W'));
        WithKey(VkControl, () => Key('W'));
        WithKey(VkControl, () => Key(0x09));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_window.View, Is.Null);
            Assert.That(PagePixels().Distinct().Count(), Is.GreaterThan(1));
        }
    }

    [Test]
    public void SwitchTab_WhileSearching_ClosesTheSearch()
    {
        Open(TestPdf.WithPages(1));
        Open(TestPdf.WithPages(2, "needle"), "b.pdf");
        var second = _window.View!;
        WithKey(VkControl, () => Key('F'));
        Type("needle");

        WithKey(VkControl, () => SendMessageW(Editor, WmKeyDown, 0x09, 0));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_window.View, Is.Not.SameAs(second));
            Assert.That(second.Text.Results, Is.Null);
            Assert.That(IsWindowVisible(Editor), Is.False);
        }
    }

    [Test]
    public void Reopen_ClosedPdf_ReturnsToPlaceZoomAndRotation()
    {
        Open(TestPdf.Mixed());
        Click(ViewCommand.RotateRight);
        Viewport.SetZoom(Zoom.Custom(2));
        Viewport.GoTo(2, new PointF(0, 300));
        var before = Viewport.State;

        WithKey(VkControl, () => Key('W'));
        Open(TestPdf.Mixed());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Viewport.CurrentPage, Is.EqualTo(2));
            Assert.That(Viewport.State.Place.Offset, Is.EqualTo(before.Place.Offset).Within(0.01));
            Assert.That((Viewport.Zoom, Viewport.Rotation), Is.EqualTo((before.Zoom, before.Rotation)));
        }
    }

    [Test]
    public void Destroy_SeveralTabs_KeepsThePlaceOfEach()
    {
        Open(TestPdf.WithPages(9));
        Key(0x23);
        Open(TestPdf.WithPages(2), "b.pdf");

        _ = SendMessageW(_window.Handle, WmDestroy, 0, 0);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_states.Keys.Select(Path.GetFileName), Is.EquivalentTo(["a.pdf", "b.pdf"]));
            Assert.That(_states.Single(s => s.Key.EndsWith("a.pdf", StringComparison.Ordinal)).Value.Place.Page, Is.GreaterThan(5));
        }
    }

    [Test]
    public void FileChanged_ByAnotherProgram_ReloadsAtTheSamePlace()
    {
        Open(TestPdf.WithPages(9));
        Viewport.GoTo(5);
        var old = _window.View;

        _ = _folder.Write("a.pdf", TestPdf.WithPages(12));
        PumpUntil(() => _window.View != old && _window.View!.IsSettled);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_window.View!.PageText, Is.EqualTo("6 / 12"));
            Assert.That(_window.Tabs, Has.Count.EqualTo(1));
        }
    }

    [Test]
    public void FileChanged_IntoSomethingUnreadable_KeepsTheOldPages()
    {
        Open(TestPdf.WithPages(3));
        var old = _window.View;

        _ = _folder.Write("a.pdf", [1, 2, 3]);
        var clock = Stopwatch.StartNew();
        PumpUntil(() => clock.Elapsed > TimeSpan.FromSeconds(1));
        var afterBroken = _window.View;
        _ = _folder.Write("a.pdf", TestPdf.WithPages(4));
        PumpUntil(() => _window.View != old && _window.View!.IsSettled);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(afterBroken, Is.SameAs(old));
            Assert.That(_window.View!.PageText, Is.EqualTo("1 / 4"));
        }
    }

    [Test]
    public void ProtectedPdf_WrongThenRightPassword_Opens()
    {
        _window.Open(_folder.Write("a.pdf", File.ReadAllBytes(Path.Combine(TestContext.CurrentContext.TestDirectory, "Pdfs", "aes256.pdf"))));
        _window.Show();
        PumpUntil(() => IsWindowVisible(Editor));
        Assert.That(PagePixels().Distinct().Count(), Is.GreaterThan(2));

        Type("wrong");
        _ = SendMessageW(Editor, WmKeyDown, VkReturn, 0);
        PumpUntil(() => _window.View is { TriedPassword: true, NeedsPassword: true } && IsWindowVisible(Editor));
        Type("secret");
        _ = SendMessageW(Editor, WmKeyDown, VkReturn, 0);
        PumpUntil(() => _window.View!.IsSettled);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_window.View!.PageText, Does.StartWith("1 / "));
            Assert.That(IsWindowVisible(Editor), Is.False);
        }
    }

    [Test]
    public void Contents_ClickAndChevron_JumpAndOpen()
    {
        Open(TestPdf.Book());
        Key(0x78);
        PumpUntil(() => _window.View!.Contents != null);
        Pump();
        var rows = _window.View!.Contents!.RowCount;

        ClickRow(1);
        var section = (Viewport.Place.Page, _window.View.CurrentSection);
        ClickRow(2, x: 12);
        var opened = _window.View.Contents.RowCount;
        ClickRow(4);
        WithKey(VkMenu, () => SendMessageW(_window.Handle, WmSysKeyDown, 0x25, 0));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(rows, Is.EqualTo(4));
            Assert.That(section, Is.EqualTo((1, (int?)1)));
            Assert.That(opened, Is.EqualTo(5));
            Assert.That(Viewport.Y, Is.Zero);
            Assert.That(_saved!.ShowSidebar, Is.True);
        }
    }

    [Test]
    public void Contents_DoubleClickOnASection_OpensAndClosesIt()
    {
        Open(TestPdf.Book());
        Key(0x78);
        PumpUntil(() => _window.View!.Contents != null);
        Pump();
        var contents = _window.View!.Contents!;
        var rows = new List<int>();

        for (var i = 0; i < 4; i++)
        {
            ClickRow(2);
            rows.Add(contents.RowCount);
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(contents[2].Page, Is.GreaterThanOrEqualTo(0));
            Assert.That(rows, Is.EqualTo([4, 5, 5, 4]));
            Assert.That(Viewport.CurrentPage, Is.EqualTo(contents[2].Page));
        }
    }

    [Test]
    public void Contents_PdfWithoutAny_SaysSo()
    {
        Open(TestPdf.WithPages(1));

        Key(0x78);
        PumpUntil(() => _window.View!.Contents != null);

        Assert.That(PagePixels().Distinct().Count(), Is.GreaterThan(3));
    }

    [Test]
    public void Thumbnails_ShownScrolledAndClicked_JumpToThePage()
    {
        Open(TestPdf.WithPages(40));
        Key(0x78);
        Click(ViewCommand.ShowThumbnails);
        PumpUntil(() => _window.View!.IsSettled);
        var rows = _window.View!.ThumbnailRows;

        _ = SendMessageW(_window.Handle, WmMouseWheel, (-120 * 5) << 16, AtScreen(new Point(50, 300)));
        var scrolled = rows.Y;
        PumpUntil(() => _window.View.IsSettled);
        var row = rows.Visible.First + 1;
        ClickRow(row);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(scrolled, Is.GreaterThan(0));
            Assert.That(row, Is.GreaterThan(1));
            Assert.That(Viewport.CurrentPage, Is.EqualTo(row));
            Assert.That(_saved!.SidebarPanel, Is.EqualTo(SidebarPanel.Thumbnails));
        }
    }

    [Test]
    public void Thumbnails_PageJump_FollowsInTheList()
    {
        Open(TestPdf.WithPages(40));
        Key(0x78);
        Click(ViewCommand.ShowThumbnails);

        Key(0x23);
        PumpUntil(() => _window.View!.IsSettled && _window.View.ThumbnailRows.Visible.Last == 39);

        Assert.That(_window.View!.ThumbnailRows.Y, Is.GreaterThan(0));
    }

    [Test]
    public void Sidebar_ScrollThumbDragged_ReachesTheLastPage()
    {
        Open(TestPdf.WithPages(40));
        Key(0x78);
        Click(ViewCommand.ShowThumbnails);
        var thumb = new Point(_window.PageArea().Left - (int)(6 * DpiScale), _window.PageArea().Top + (int)(45 * DpiScale));

        Drag(thumb, thumb with { Y = 3000 });

        Assert.That(_window.View!.ThumbnailRows.Visible.Last, Is.EqualTo(39));
    }

    [Test]
    public void Sidebar_EdgeDragged_ChangesItsWidthWithinLimits()
    {
        Open(TestPdf.WithPages(1));
        Key(0x78);
        var edge = new Point(_window.PageArea().Left, 400);
        var shape = ShapeAt(edge);

        Drag(edge, edge with { X = edge.X + 60 });
        var wider = _window.PageArea().Left;
        Drag(edge with { X = wider }, edge with { X = 5 });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(shape, Is.EqualTo(PointerShape.Resize));
            Assert.That(wider, Is.EqualTo(edge.X + 60).Within(1));
            Assert.That(_saved!.SidebarWidth, Is.EqualTo(Sidebar.MinWidth));
            Assert.That(Viewport.Size.Width, Is.EqualTo(_window.PageArea().Width));
        }
    }

    [Test]
    public void FullScreen_F11AndEscape_HidesEverythingButThePagesAndComesBack()
    {
        Open(TestPdf.WithPages(3, "needle"));
        Key(0x78);
        _ = GetClientRect(_window.Handle, out var before);

        Key(0x7A);
        var full = _window.PageArea().Location;
        WithKey(VkControl, () => Key('F'));
        var searching = _window.PageArea().Top;
        _ = SendMessageW(Editor, WmKeyDown, VkEscape, 0);
        var stillFull = _window.PageArea().Top;
        Key((int)VkEscape);
        _ = GetClientRect(_window.Handle, out var after);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(full, Is.EqualTo(Point.Empty));
            Assert.That(searching, Is.EqualTo(TopBar.Height(DpiScale)));
            Assert.That(stillFull, Is.Zero);
            Assert.That(after, Is.EqualTo(before));
            Assert.That(_window.PageArea().Left, Is.GreaterThan(0));
        }
    }

    [Test]
    public void FullScreen_GoToPage_BringsTheBarOnlyWhileTyping()
    {
        Open(TestPdf.WithPages(9));
        Key(0x7A);

        WithKey(VkControl, () => Key('G'));
        var typing = _window.PageArea().Top;
        Type("4");
        _ = SendMessageW(Editor, WmKeyDown, VkReturn, 0);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(typing, Is.GreaterThan(0));
            Assert.That(_window.PageArea().Top, Is.Zero);
            Assert.That(Viewport.CurrentPage, Is.EqualTo(3));
        }
    }

    [Test]
    public void Minimize_AndRestore_KeepsThePlace()
    {
        Open(TestPdf.WithPages(9));
        Viewport.GoTo(4, new PointF(0, 200));
        var before = Viewport.State;

        ClickFrame(HtMinButton);
        PumpUntil(() => IsIconic(_window.Handle));
        _window.BringToFront();
        PumpUntil(() => !IsIconic(_window.Handle) && _window.View!.IsSettled);

        Assert.That(Viewport.State, Is.EqualTo(before));
    }

    [Test]
    public void TitleBar_EachPart_IsKnownToWindows()
    {
        Open(TestPdf.WithPages(1));
        var free = _window.BarItems.First(i => i.Command == ViewCommand.Open).Bounds.Right + 10;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(HitAt(Center(_window.TabItems[0].Bounds)), Is.EqualTo(HtClient));
            Assert.That(HitAt(new Point(free, 20)), Is.EqualTo(HtCaption));
            Assert.That(HitAt(new Point(free, 0)), Is.EqualTo(HtTop));
            Assert.That(HitAt(new Point(0, 0)), Is.EqualTo(HtTopLeft));
            Assert.That(HitAt(CenterOf(ViewCommand.Minimize)), Is.EqualTo(HtMinButton));
            Assert.That(HitAt(CenterOf(ViewCommand.Maximize)), Is.EqualTo(HtMaxButton));
            Assert.That(HitAt(CenterOf(ViewCommand.CloseWindow)), Is.EqualTo(HtClose));
            Assert.That(HitAt(new Point(300, 300)), Is.EqualTo(HtClient));
        }
    }

    [Test]
    public void MaximizeButton_PressedTwice_FillsTheScreenAndRestores()
    {
        Open(TestPdf.WithPages(1));
        _ = SendMessageW(_window.Handle, WmFrameMouseMove, HtMaxButton, AtScreen(CenterOf(ViewCommand.Maximize)));

        ClickFrame(HtMaxButton);
        PumpUntil(() => _window.BarItems.Any(i => i.Command == ViewCommand.Restore));
        var tabs = _window.TabItems[0].Bounds.Top;
        ClickFrame(HtMaxButton);
        PumpUntil(() => _window.BarItems.Any(i => i.Command == ViewCommand.Maximize));
        _ = SendMessageW(_window.Handle, WmFrameMouseLeave, 0, 0);

        Assert.That(tabs, Is.Zero);
    }

    private static Point Center(Rectangle bounds) => new(bounds.X + (bounds.Width / 2), bounds.Y + (bounds.Height / 2));

    private Point CenterOf(ViewCommand command) => Center(_window.BarItems.First(i => i.Command == command).Bounds);

    private void ClickRow(int row, int x = 90)
    {
        var rows = _window.View!.Contents != null && _saved!.SidebarPanel == SidebarPanel.Contents ? _window.View.ContentsRows : _window.View.ThumbnailRows;
        var top = _window.PageArea().Bottom - rows.View;
        var at = new Point((int)(x * DpiScale), top + rows.Top(row) + (rows.RowHeight / 2));
        Drag(at, at);
    }

    private void ClickFrame(nint part)
    {
        _ = SendMessageW(_window.Handle, WmFrameLeftDown, part, 0);
        _ = SendMessageW(_window.Handle, WmFrameLeftUp, part, 0);
    }

    private nint HitAt(Point at) => SendMessageW(_window.Handle, WmHitTest, 0, AtScreen(at));

    private nint AtScreen(Point at)
    {
        var point = new ScreenPoint { X = at.X, Y = at.Y };
        _ = ClientToScreen(_window.Handle, ref point);
        return At(new Point(point.X, point.Y));
    }

    private SearchResults? Results => _window.View!.Text.Results;

    private void OpenArticle()
    {
        Open(TestPdf.Article());
        PumpUntil(() => _window.View!.Text.IsRead(0));
    }

    private void SelectWord()
    {
        var word = OnPage(0, 110, 188);
        Drag(OnPage(0, 400, 300), OnPage(0, 400, 300));
        Drag(word, word);
        Drag(word, word);
        Assert.That(_window.SelectionBarBounds, Is.Not.Null);
    }

    private PointerShape ShapeAt(Point at)
    {
        _ = SendMessageW(_window.Handle, WmMouseMove, 0, At(at));
        return _window.Shape;
    }

    private Point OnPage(int page, float x, float y)
    {
        var at = Viewport.ToScreen(page, new RectangleF(x, y, 0, 0)).Location;
        return new Point(at.X, at.Y + _window.PageArea().Top);
    }

    [Test]
    public void DpiChanged_ToADoubledScreen_ScalesThePages()
    {
        Open(TestPdf.WithPages(1));
        Viewport.SetZoom(Zoom.Custom(1));
        var bounds = new ClientRect { Right = 1600, Bottom = 1400 };
        var suggested = Marshal.AllocHGlobal(Marshal.SizeOf<ClientRect>());
        Marshal.StructureToPtr(bounds, suggested, false);

        _ = SendMessageW(_window.Handle, WmDpiChanged, (192 << 16) | 192, suggested);
        Marshal.FreeHGlobal(suggested);

        Assert.That(Viewport.Layout[0].Size.Width, Is.EqualTo(612 * 2 * 96 / 72));
    }

    [Test]
    public void ThemeChange_InWindows_RedrawsWithoutTouchingTheDocument()
    {
        Open(TestPdf.WithPages(1));

        _ = SendMessageW(_window.Handle, WmSettingChange, 0, 0);
        PumpUntil(() => _window.View!.IsSettled);

        Assert.That(Viewport.CurrentPage, Is.Zero);
    }

    [Test]
    public void Destroy_WindowClosed_EndsTheMessageLoop()
    {
        _ = SendMessageW(_window.Handle, WmDestroy, 0, 0);

        uint last = 0;
        while (last != WmQuit && PeekMessageW(out var message, 0, 0, 0, 1))
        {
            last = message.Id;
        }

        Assert.That(last, Is.EqualTo(WmQuit));
    }

    private nint Editor => GetWindow(_window.Handle, FirstChild);

    private void Keep(IReadOnlyList<(string Path, DocumentState State)> states)
    {
        foreach (var (path, state) in states)
        {
            _states[path] = state;
        }
    }

    private void Open(byte[] pdf, string name = "a.pdf")
    {
        _window.Open(_folder.Write(name, pdf));
        _window.Show();
        PumpUntil(() => _window.View!.IsSettled);
    }

    private void Click(ViewCommand command)
    {
        var center = CenterOf(command);
        Drag(center, center);
    }

    private void Drag(Point from, Point to)
    {
        _ = SendMessageW(_window.Handle, WmMouseMove, 0, At(from));
        _ = SendMessageW(_window.Handle, WmLeftDown, 1, At(from));
        if (from != to)
        {
            _ = SendMessageW(_window.Handle, WmMouseMove, 1, At(to));
        }

        _ = SendMessageW(_window.Handle, WmLeftUp, 0, At(to));
        Pump();
    }

    private void HoldUntil(Point from, Point to, Func<bool> done)
    {
        var (x, y) = (Viewport.X, Viewport.Y);
        PumpUntil(() =>
        {
            var isInterrupted = GetCapture() != _window.Handle;
            if (isInterrupted)
            {
                Viewport.ScrollTo(x, y);
                _ = SendMessageW(_window.Handle, WmLeftDown, 1, At(from));
                _ = SendMessageW(_window.Handle, WmMouseMove, 1, At(to));
            }

            return done();
        });
        _ = SendMessageW(_window.Handle, WmLeftUp, 0, At(to));
    }

    private void Key(int key)
    {
        _ = SetKeyboardState(PressedKeys);
        _ = SendMessageW(_window.Handle, WmKeyDown, key, 0);
    }

    private void Type(string text)
    {
        foreach (var c in text)
        {
            _ = SendMessageW(Editor, WmChar, c, 0);
        }
    }

    private static void WithKey(int key, Action action)
    {
        PressedKeys[key] = 0x80;
        _ = SetKeyboardState(PressedKeys);
        action();
        PressedKeys[key] = 0;
        _ = SetKeyboardState(PressedKeys);
    }

    private static nint At(Point point) => (point.Y << 16) | (point.X & 0xFFFF);

    private static void Pump()
    {
        while (PeekMessageW(out var message, 0, 0, 0, 1))
        {
            if (!IsRealInput(message.Id))
            {
                _ = DispatchMessageW(in message);
            }
        }
    }

    // The tests send theirs directly, so whatever is queued comes from the mouse and keyboard of whoever uses the computer.
    private static bool IsRealInput(uint message) => message is (>= 0x00A0 and <= 0x00AD) or (>= 0x0100 and <= 0x0109) or (>= 0x0200 and <= 0x020E);

    private static void PumpUntil(Func<bool> done)
    {
        var clock = Stopwatch.StartNew();
        while (!done())
        {
            Assert.That(clock.Elapsed, Is.LessThan(Timeout));
            Pump();
            Thread.Sleep(1);
        }
    }

    private IEnumerable<uint> PagePixels()
    {
        Pump();
        _ = DwmFlush();
        _ = GetClientRect(_window.Handle, out var client);
        using var surface = new DibSurface(new Size(client.Right, client.Bottom));
        _ = PrintWindow(_window.Handle, surface.Dc, ClientOnlyFullContent);
        return [.. surface.Pixels()[(client.Right * _window.PageArea().Top)..].ToArray().Select(p => p & RgbMask)];
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ClientRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ScreenPoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Message
    {
        public nint Window;
        public uint Id;
        public nint WParam;
        public nint LParam;
        public uint Time;
        public int X;
        public int Y;
    }

    [LibraryImport("user32.dll")]
    private static partial nint GetCapture();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RedrawWindow(nint window, nint area, nint region, uint flags);

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int GetWindowTextW(nint window, [Out] char[] text, int capacity);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetClientRect(nint window, out ClientRect rect);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PrintWindow(nint window, nint dc, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    [LibraryImport("user32.dll")]
    private static partial nint SendMessageW(nint window, uint message, nint wParam, nint lParam);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PeekMessageW(out Message message, nint window, uint first, uint last, uint remove);

    [LibraryImport("user32.dll")]
    private static partial nint DispatchMessageW(in Message message);

    [LibraryImport("user32.dll")]
    private static partial nint GetWindow(nint window, uint relation);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(nint window);

    [LibraryImport("user32.dll")]
    private static partial uint GetDpiForWindow(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetKeyboardState([In] byte[] keys);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsIconic(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsZoomed(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(nint window, int command);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowRect(nint window, out ClientRect rect);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ClientToScreen(nint window, ref ScreenPoint point);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmFlush();
}