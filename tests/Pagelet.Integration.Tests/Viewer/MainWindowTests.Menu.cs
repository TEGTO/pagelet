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

    private string[] _menu = [];
    private string? _choice;

    [SetUp]
    public void ForgetMenu() => (_menu, _choice) = ([], null);

    [Test]
    public void Menu_OnThePage_RunsWhatWasChosen()
    {
        OpenArticle();

        Choose("Fit page", OnPage(0, 400, 300));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Viewport.Zoom.Mode, Is.EqualTo(ZoomMode.FitPage));
            Assert.That(_menu, Has.No.Member("Copy").And.No.Member("Delete").And.No.Member("Copy link address"));
        }
    }

    [Test]
    public void Menu_FromTheKeyboard_Opens()
    {
        OpenArticle();

        SendMessageW(_window.Handle, WmContextMenu, _window.Handle, -1);

        Assert.That(_menu, Has.Member("Select all"));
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

        Assert.That(_menu, Has.Member("Underline"));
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