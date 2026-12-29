using Pagelet.Annotations;
using Pagelet.App;
using Pagelet.Settings;
using Pagelet.Tests.Shared;
using Pagelet.Viewer;
using System.Drawing;

namespace Pagelet.Integration.Tests.Viewer;

public sealed partial class MainWindowTests
{
    [Test]
    public void Options_Theme_ChangesAtOnceAndIsSaved()
    {
        OpenArticle();
        Click(ViewCommand.Options);
        Pump();
        var dark = PagePixels().First();

        Click(ViewCommand.LightTheme);
        Pump();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_saved!.Theme, Is.EqualTo(Theme.Light));
            Assert.That(PagePixels().First(), Is.Not.EqualTo(dark));
            Assert.That(_window.OptionsBounds, Is.Not.Null);
        }
    }

    [TestCase(ViewCommandName.FitPage, "FitPage")]
    [TestCase(ViewCommandName.ActualSize, "Custom")]
    public void Options_DefaultZoom_AppliesToTheNextNewPdfOnly(string command, string mode)
    {
        Open(TestPdf.WithPages(2), "a.pdf");
        Click(ViewCommand.Options);
        Click(Enum.Parse<ViewCommand>(command));
        var before = Viewport.Zoom.Mode;

        ShowFile(_folder.Write("b.pdf", TestPdf.WithPages(2)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(before, Is.EqualTo(ZoomMode.FitWidth));
            Assert.That(Viewport.Zoom.Mode.ToString(), Is.EqualTo(mode));
        }
    }

    [Test]
    public void Options_KeepOutsideThePdf_StoresUnsavedChangesAndBackAgainOffersToSaveThem()
    {
        OpenArticle();
        AddRectangle();
        var unsaved = Notes.HasChanges;

        Click(ViewCommand.Options);
        Click(ViewCommand.ToggleWriteIntoPdf);
        PumpUntil(() => !Notes.CanSave);
        var kept = Directory.GetFiles(ChangesPath).Length;
        Click(ViewCommand.ToggleWriteIntoPdf);
        PumpUntil(() => Notes.CanSave);
        var wouldAsk = Notes.HasChanges;
        WithKey(VkControl, () => Key('S'));
        PumpUntil(() => !Notes.CanSave);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((unsaved, kept, wouldAsk), Is.EqualTo((true, 1, false)));
            Assert.That(_saved!.WriteIntoPdf, Is.True);
            Assert.That(SavedKinds(), Is.EqualTo([AnnotationKind.Rectangle]));
            Assert.That(Directory.GetFiles(ChangesPath), Is.Empty);
        }
    }

    [Test]
    public void Options_KeepOutsideThePdfWithNothingChanged_StoresNothing()
    {
        OpenArticle();
        Click(ViewCommand.Options);

        Click(ViewCommand.ToggleWriteIntoPdf);
        WithKey(VkControl, () => Key('W'));

        Assert.That(Directory.Exists(ChangesPath), Is.False);
    }

    [Test]
    public void Options_Links_LeadToLicenceAndSource()
    {
        _window.Show();
        Click(ViewCommand.Options);
        Click(ViewCommand.ShowLicence);
        Click(ViewCommand.ShowSource);

        Assert.That(_opened, Is.EqualTo([AppInfo.Licence, AppInfo.Source]));
    }

    [Test]
    public void Options_ClickBesideThemOrEscapeOrTheKey_Closes()
    {
        OpenArticle();
        var closed = new List<bool>();

        WithKey(VkControl, () => Key(0xBC));
        closed.Add(_window.OptionsBounds == null);
        var beside = OnPage(0, 73, 188);
        Drag(beside, beside);
        closed.Add(_window.OptionsBounds == null);
        WithKey(VkControl, () => Key(0xBC));
        Key((int)VkEscape);
        closed.Add(_window.OptionsBounds == null);
        WithKey(VkControl, () => Key(0xBC));
        WithKey(VkControl, () => Key(0xBC));
        closed.Add(_window.OptionsBounds == null);

        Assert.That(closed, Is.EqualTo([false, true, true, true]));
    }

    [Test]
    public void Options_ClickOnTheirBackground_ReachesNothingBelow()
    {
        OpenArticle();
        Key(VkF6);
        Click(ViewCommand.Options);
        var corner = _window.OptionsBounds!.Value.Location + new Size(3, 3);

        Drag(corner, corner);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_window.OptionsBounds, Is.Not.Null);
            Assert.That(_window.ActiveTool, Is.EqualTo(AnnotationKind.Pen));
            Assert.That(Notes.Draft, Is.Null);
        }
    }

    [Test]
    public void Options_InFullScreen_BringTheBarWhileOpen()
    {
        OpenArticle();
        Key(VkF11);
        WithKey(VkControl, () => Key(0xBC));
        var open = _window.BarItems.Any(i => i.Command == ViewCommand.Options);
        Key((int)VkEscape);
        var closed = _window.BarItems.Any(i => i.Command == ViewCommand.Options);

        Assert.That((open, closed), Is.EqualTo((true, false)));
    }

    private static class ViewCommandName
    {
        public const string FitPage = nameof(ViewCommand.OpenAtFitPage);
        public const string ActualSize = nameof(ViewCommand.OpenAtActualSize);
    }
}