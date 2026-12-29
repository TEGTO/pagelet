using Pagelet.Annotations;
using Pagelet.Document;
using Pagelet.Native;
using Pagelet.Settings;
using Pagelet.Tests.Shared;
using Pagelet.Viewer;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;

namespace Pagelet.Integration.Tests.Viewer;

public sealed partial class MainWindowTests
{
    private const uint WmClose = 0x0010;
    private const uint WmQueryEndSession = 0x0011;
    private const int VkDelete = 0x2E;
    private const int VkF6 = 0x75;
    private const int VkF9 = 0x78;
    private const int VkF11 = 0x7A;

    private AnnotationLayer Notes => _window.View!.Annotations;

    private string FilePath => Path.Combine(_folder.Path, "a.pdf");

    [Test]
    public void Pen_Drag_DrawsAndUndoesAndDrawsAgain()
    {
        OpenArticle();
        Key(VkF6);

        Drag(OnPage(0, 300, 300), OnPage(0, 400, 350));
        WaitForNotes(1);
        var drawn = Notes.On(0)[0];
        var pixels = PagePixels().Count(p => p == (ToolStyles.Red & RgbMask));
        WithKey(VkControl, () => Key('Z'));
        WaitForNotes(0);
        var afterUndo = (Notes.CanUndo, Notes.CanRedo);
        Click(ViewCommand.Redo);
        WaitForNotes(1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((drawn.Kind, drawn.Width), Is.EqualTo((AnnotationKind.Pen, 2f)));
            Assert.That(drawn.Lines[0][^1].X, Is.EqualTo(400).Within(1));
            Assert.That(pixels, Is.GreaterThan(50));
            Assert.That(afterUndo, Is.EqualTo((false, true)));
            Assert.That(_window.ActiveTool, Is.EqualTo(AnnotationKind.Pen));
            Assert.That(_saved!.ShowAnnotateBar, Is.True);
        }
    }

    [Test]
    public void Highlight_TextSelected_MarksItAtOnce()
    {
        OpenArticle();
        SelectWord();

        Click(ViewCommand.Highlight);
        WaitForNotes(1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Notes.On(0)[0].Kind, Is.EqualTo(AnnotationKind.Highlight));
            Assert.That(Notes.On(0)[0].Lines, Has.Length.EqualTo(1));
            Assert.That(_window.View!.Text.Selection, Is.Null);
            Assert.That(_window.ActiveTool, Is.Null);
            Assert.That(_window.SelectionBarBounds, Is.Null);
        }
    }

    [Test]
    public void Underline_AsATool_MarksWhatIsDraggedOverUntilEscape()
    {
        OpenArticle();
        Key('U');
        var inHand = _window.ActiveTool;

        Drag(OnPage(0, 73, 188), OnPage(0, 200, 202));
        WaitForNotes(1);
        Drag(OnPage(0, 300, 188), OnPage(0, 350, 188));
        WaitForNotes(2);
        Key((int)VkEscape);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(inHand, Is.EqualTo(AnnotationKind.Underline));
            Assert.That(Notes.On(0)[0].Lines, Has.Length.EqualTo(2));
            Assert.That(_window.ActiveTool, Is.Null);
            Assert.That(_window.BarItems.Select(i => i.Command), Has.None.EqualTo(ViewCommand.Pen));
        }
    }

    [Test]
    public void Note_TypedThenClickedAgain_KeepsAndEditsItsText()
    {
        OpenArticle();
        Key('N');
        Drag(OnPage(0, 400, 300), OnPage(0, 400, 300));
        Type("First\rsecond");
        _ = SendMessageW(_window.Handle, WmMouseWheel, -120 << 16, 0);
        WaitForNotes(1);
        var text = Notes.On(0)[0].Text;
        Key((int)VkEscape);

        var icon = OnPage(0, 410, 310);
        _ = SendMessageW(_window.Handle, WmMouseMove, 0, At(icon));
        var withBubble = PagePixels().ToArray();
        Drag(icon, icon);
        Type("!");
        WithKey(VkControl, () => SendMessageW(Editor, WmKeyDown, VkReturn, 0));
        PumpUntil(() => Notes.On(0)[0].Text.EndsWith('!'));
        Drag(icon, icon);
        Type("?");
        _ = SendMessageW(Editor, WmKeyDown, VkEscape, 0);
        Pump();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(text, Is.EqualTo("First\nsecond"));
            Assert.That(withBubble, Is.Not.EqualTo(PagePixels().ToArray()));
            Assert.That(Notes.On(0)[0].Text, Is.EqualTo("First\nsecond!"));
            Assert.That(Notes.Selected?.Kind, Is.EqualTo(AnnotationKind.Note));
        }
    }

    [Test]
    public void Note_NothingTyped_AddsNothing()
    {
        OpenArticle();
        Key('N');
        Drag(OnPage(0, 400, 300), OnPage(0, 400, 300));
        Key((int)VkEscape);

        Assert.That(Notes.HasChanges, Is.False);
    }

    [Test]
    public void Note_OnSelectedText_HighlightsItWithTheText()
    {
        OpenArticle();
        SelectWord();

        Key('N');
        Type("Why?");
        _ = SendMessageW(_window.Handle, WmLeftDown, 1, At(OnPage(0, 400, 400)));
        _ = SendMessageW(_window.Handle, WmLeftUp, 0, At(OnPage(0, 400, 400)));
        WaitForNotes(1);

        Assert.That((Notes.On(0)[0].Kind, Notes.On(0)[0].Text), Is.EqualTo((AnnotationKind.Highlight, "Why?")));
    }

    [Test]
    public void TextBox_MoreTextThanFits_GrowsAndDoubleClickEditsIt()
    {
        OpenArticle();
        Key('T');
        Drag(OnPage(0, 300, 300), OnPage(0, 380, 320));
        Type("a text that needs several lines in such a narrow box");
        Key((int)VkEscape);
        WaitForNotes(1);
        var first = Notes.On(0)[0];
        Key((int)VkEscape);

        var middle = OnPage(0, 340, 310);
        Drag(middle, middle);
        Drag(middle, middle);
        Type(" now");
        Click(ViewCommand.Annotate);
        PumpUntil(() => Notes.On(0)[0].Text.EndsWith("now", StringComparison.Ordinal));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first.Area.Height, Is.GreaterThan(50));
            Assert.That(first.Area.Width, Is.EqualTo(80).Within(1.5));
            Assert.That(first.Color, Is.EqualTo(ToolStyles.Black));
        }
    }

    [Test]
    public void Rectangle_SelectedByItsEdge_ChangesColorMovesAndIsDeleted()
    {
        OpenArticle();
        AddRectangle();
        var edge = OnPage(0, 300, 317);

        Drag(edge, edge);
        Click(ViewCommand.Color3);
        PumpUntil(() => Notes.On(0)[0].Color == ToolStyles.Colors[2]);
        Click(ViewCommand.CustomColor);
        PumpUntil(() => Notes.On(0)[0].Color == PickedColor);
        Drag(edge, OnPage(0, 340, 327));
        PumpUntil(() => Notes.On(0)[0].Area.X > 330);
        var moved = Notes.On(0)[0].Area;
        Key(VkDelete);
        WaitForNotes(0);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(moved.Location.X, Is.EqualTo(340).Within(1.5));
            Assert.That(moved.Location.Y, Is.EqualTo(310).Within(1.5));
            Assert.That(_saved!.Tools[AnnotationKind.Rectangle].Color, Is.EqualTo(PickedColor));
            Assert.That(_window.SelectionBarBounds, Is.Null);
        }
    }

    [Test]
    public void Rectangle_NotSelected_DraggingItsEdgeLeavesItWhereItIs()
    {
        OpenArticle();
        AddRectangle();
        Drag(OnPage(0, 500, 500), OnPage(0, 500, 500));
        var before = Notes.On(0)[0].Area;

        Drag(OnPage(0, 300, 330), OnPage(0, 340, 340));
        Pump();

        Assert.That((Notes.On(0)[0].Area, Notes.Selected), Is.EqualTo((before, (Annotation?)null)));
    }

    [Test]
    public void Rectangle_Selected_IsMovedFromAnywhereInItsBox()
    {
        OpenArticle();
        AddRectangle();
        var middle = OnPage(0, 350, 330);
        var shape = ShapeAt(middle);

        Drag(middle, OnPage(0, 390, 350));
        PumpUntil(() => Notes.On(0)[0].Area.X > 330);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(shape, Is.EqualTo(PointerShape.Move));
            Assert.That(Notes.On(0)[0].Area.Location.X, Is.EqualTo(340).Within(1.5));
            Assert.That(Notes.On(0)[0].Area.Location.Y, Is.EqualTo(320).Within(1.5));
        }
    }

    [Test]
    public void Rectangle_JustDrawnWithTheToolStillInHand_CanBeResizedAndMoved()
    {
        OpenArticle();
        Key('R');
        Drag(OnPage(0, 300, 300), OnPage(0, 400, 360));
        PumpUntil(() => Notes.Selected != null);

        var corner = new Size(3, 3);
        Drag(OnPage(0, 400, 360) + corner, OnPage(0, 450, 420) + corner);
        PumpUntil(() => Notes.On(0)[0].Area.Width > 120);
        Drag(OnPage(0, 350, 330), OnPage(0, 370, 330));
        PumpUntil(() => Notes.On(0)[0].Area.X > 310);

        Assert.That((Notes.On(0).Length, _window.ActiveTool), Is.EqualTo((1, AnnotationKind.Rectangle)));
    }

    [Test]
    public void Pen_ClickOnAStroke_SelectsItAndDraggingItsBoxMovesIt()
    {
        OpenArticle();
        Key('P');
        Drag(OnPage(0, 300, 300), OnPage(0, 400, 350));
        WaitForNotes(1);
        var afterDrawing = Notes.Selected;

        Drag(OnPage(0, 350, 325), OnPage(0, 350, 325));
        var selected = Notes.Selected;
        Drag(OnPage(0, 380, 310), OnPage(0, 380, 350));
        PumpUntil(() => Notes.On(0)[0].Area.Y > 320);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(afterDrawing, Is.Null);
            Assert.That(selected?.Kind, Is.EqualTo(AnnotationKind.Pen));
            Assert.That(Notes.On(0), Has.Length.EqualTo(1));
        }
    }

    [Test]
    public void Pen_StrokeAcrossAnother_DrawsInsteadOfMoving()
    {
        OpenArticle();
        Key('P');
        Drag(OnPage(0, 300, 300), OnPage(0, 400, 350));
        WaitForNotes(1);

        Drag(OnPage(0, 350, 325), OnPage(0, 350, 400));

        Assert.That(() => WaitForNotes(2), Throws.Nothing);
    }

    [Test]
    public void Color_WithAToolAndASelection_ChangesTheSelectedOne()
    {
        OpenArticle();
        Key('R');
        Drag(OnPage(0, 300, 300), OnPage(0, 400, 360));
        PumpUntil(() => Notes.Selected != null);

        Click(ViewCommand.Color3);
        PumpUntil(() => Notes.On(0)[0].Color == ToolStyles.Colors[2]);

        Assert.That(_saved!.Tools[AnnotationKind.Rectangle].Color, Is.EqualTo(ToolStyles.Colors[2]));
    }

    [Test]
    public void Arrow_WidthChosen_IsUsedAndRemembered()
    {
        OpenArticle();
        Key('A');
        EnterWidth("4");

        Drag(OnPage(0, 300, 300), OnPage(0, 400, 350));
        Drag(OnPage(0, 300, 400), OnPage(0, 300, 400));
        WaitForNotes(1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Notes.On(0)[0].Width, Is.EqualTo(4));
            Assert.That(_saved!.Tools[AnnotationKind.Arrow].Width, Is.EqualTo(4));
        }
    }

    [Test]
    public void Width_OfTheSelectedArrow_ChangesWhenTheFieldIsLeft()
    {
        OpenArticle();
        Key('A');
        Drag(OnPage(0, 300, 300), OnPage(0, 400, 350));
        PumpUntil(() => Notes.Selected != null);

        Click(ViewCommand.EditWidth);
        Type("7,5");
        Drag(OnPage(0, 500, 600), OnPage(0, 500, 600));
        PumpUntil(() => Notes.On(0)[0].Width > 7);

        Assert.That((Notes.On(0)[0].Width, _saved!.Tools[AnnotationKind.Arrow].Width), Is.EqualTo((7.5f, 7.5f)));
    }

    [Test]
    public void TextBox_LargerTextChosen_GrowsAndIsUsedForTheNextOne()
    {
        OpenArticle();
        Key('T');
        Drag(OnPage(0, 300, 300), OnPage(0, 420, 320));
        Type("some words to wrap");
        Key((int)VkEscape);
        PumpUntil(() => Notes.Selected != null);
        var first = Notes.On(0)[0];

        EnterWidth("30");
        PumpUntil(() => Notes.On(0)[0].Width > 20);
        var changed = Notes.On(0)[0];

        using (Assert.EnterMultipleScope())
        {
            Assert.That((first.Width, changed.Width), Is.EqualTo((12f, 30f)));
            Assert.That(changed.Area.Height, Is.GreaterThan(first.Area.Height * 2));
            Assert.That(_saved!.Tools[AnnotationKind.TextBox].Width, Is.EqualTo(30));
        }
    }

    [Test]
    public void Note_Cross_KeepsTheTextAndDoesNotReachThePage()
    {
        OpenArticle();
        Key('N');
        Drag(OnPage(0, 300, 300), OnPage(0, 300, 300));
        Type("Kept");
        Click(ViewCommand.CloseNote);
        WaitForNotes(1);
        Pump();

        Assert.That((Notes.On(0).Length, Notes.On(0)[0].Text, _window.BarItems.Any(i => i.Command == ViewCommand.CloseNote)), Is.EqualTo((1, "Kept", false)));
    }

    [Test]
    public void Highlight_WithANote_ShowsAMarkThatOpensIt()
    {
        OpenArticle();
        SelectWord();
        Key('N');
        Type("Why?");
        Click(ViewCommand.CloseNote);
        WaitForNotes(1);
        _ = SendMessageW(_window.Handle, WmMouseMove, 0, At(OnPage(0, 500, 600)));
        var end = Notes.On(0)[0].Lines[^1][1];
        var mark = OnPage(0, end.X, Notes.On(0)[0].Lines[^1][0].Y) + new Size(2, -2);
        var shape = ShapeAt(mark);

        Drag(mark, mark);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(shape, Is.EqualTo(PointerShape.Link));
            Assert.That(_window.BarItems.Select(i => i.Command), Has.Some.EqualTo(ViewCommand.CloseNote));
        }
    }

    [TestCase(nameof(AnnotationKind.Arrow), 2f, 3f, 1f)]
    [TestCase(nameof(AnnotationKind.Arrow), 1f, 2f, 0.75f)]
    [TestCase(nameof(AnnotationKind.Arrow), 0.75f, 1f, 0.5f)]
    [TestCase(nameof(AnnotationKind.Arrow), 7.5f, 8f, 7f)]
    [TestCase(nameof(AnnotationKind.TextBox), 12f, 13f, 11f)]
    public void StepPoints_UpAndDown_GoesToTheNextRoundNumber(string kind, float from, float up, float down) =>
        Assert.That((MainWindow.StepPoints(from, Enum.Parse<AnnotationKind>(kind), up: true), MainWindow.StepPoints(from, Enum.Parse<AnnotationKind>(kind), up: false)), Is.EqualTo((up, down)));

    [Test]
    public void Width_ButtonsClickedQuickly_CountEveryClickAndStopAtTheLimit()
    {
        OpenArticle();
        Key('A');
        Drag(OnPage(0, 300, 300), OnPage(0, 400, 350));
        PumpUntil(() => Notes.Selected != null);

        Click(ViewCommand.Thicker);
        Click(ViewCommand.Thicker);
        Click(ViewCommand.Thicker);
        PumpUntil(() => !Notes.IsWaiting);
        var thick = Notes.On(0)[0].Width;
        EnterWidth("900");
        PumpUntil(() => !Notes.IsWaiting);
        Click(ViewCommand.Thicker);
        PumpUntil(() => !Notes.IsWaiting);

        Assert.That((thick, Notes.On(0)[0].Width), Is.EqualTo((5f, 100f)));
    }

    [TestCase("3", 3f)]
    [TestCase(" 2,5 pt", 2.5f)]
    [TestCase("900", 900f)]
    [TestCase("0", null)]
    [TestCase("wide", null)]
    public void ParsePoints_WhatIsTyped_IsRead(string text, float? points) =>
        Assert.That(MainWindow.ParsePoints(text), Is.EqualTo(points));

    [Test]
    public void FilledRectangle_Drawn_IsSelectedAndMovesWhenDraggedInside()
    {
        OpenArticle();
        Key('F');
        Drag(OnPage(0, 300, 300), OnPage(0, 400, 360));
        PumpUntil(() => Notes.Selected != null);

        Drag(OnPage(0, 350, 330), OnPage(0, 370, 330));
        PumpUntil(() => Notes.On(0)[0].Area.X > 310);

        Assert.That(Notes.On(0).Select(n => n.Kind), Is.EqualTo([AnnotationKind.FilledRectangle]));
    }

    [Test]
    public void Escape_WhileDrawing_DropsOnlyTheDrawing()
    {
        OpenArticle();
        Key('P');
        _ = SendMessageW(_window.Handle, WmLeftDown, 1, At(OnPage(0, 300, 300)));
        _ = SendMessageW(_window.Handle, WmMouseMove, 1, At(OnPage(0, 350, 350)));

        Key((int)VkEscape);
        _ = SendMessageW(_window.Handle, WmLeftUp, 0, At(OnPage(0, 350, 350)));
        Pump();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Notes.Draft, Is.Null);
            Assert.That(Notes.HasChanges, Is.False);
            Assert.That(_window.ActiveTool, Is.EqualTo(AnnotationKind.Pen));
        }
    }

    [Test]
    public void FullScreen_ToolInHand_ShowsItsBarAndEscapeDropsTheToolFirst()
    {
        OpenArticle();
        Key(VkF11);
        Key('H');
        var withTool = _window.BarItems.Select(i => i.Command).ToList();
        Key((int)VkEscape);
        var afterFirst = (_window.ActiveTool, _window.PageArea().Top);
        Key((int)VkEscape);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(withTool, Does.Contain(ViewCommand.Highlight));
            Assert.That(afterFirst, Is.EqualTo(((AnnotationKind?)null, 0)));
            Assert.That(_window.PageArea().Top, Is.Positive);
        }
    }

    [Test]
    public void Save_TwiceWithMoreInBetween_KeepsTheViewAndWritesEverything()
    {
        OpenArticle();
        var view = _window.View;
        AddRectangle();
        WithKey(VkControl, () => Key('S'));
        PumpUntil(() => !Notes.HasChanges);
        var afterFirst = SavedKinds();

        Key('N');
        Drag(OnPage(0, 400, 400), OnPage(0, 400, 400));
        Type("Later");
        WithKey(VkControl, () => SendMessageW(Editor, WmKeyDown, 'S', 0));
        PumpUntil(() => !Notes.HasChanges && !_window.View!.IsSaving);
        var clock = Stopwatch.StartNew();
        PumpUntil(() => clock.Elapsed > TimeSpan.FromMilliseconds(600));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(afterFirst, Is.EqualTo([AnnotationKind.Rectangle]));
            Assert.That(SavedKinds(), Is.EqualTo([AnnotationKind.Rectangle, AnnotationKind.Note]));
            Assert.That(_window.View, Is.SameAs(view));
            Assert.That(_window.View!.Notice, Is.Null);
        }
    }

    [TestCase(nameof(SaveChoice.Cancel), 1, 0)]
    [TestCase(nameof(SaveChoice.Other), 0, 0)]
    [TestCase(nameof(SaveChoice.Save), 0, 1)]
    public void CloseTab_UnsavedChanges_AsksWhatToDo(string answer, int tabsLeft, int saved)
    {
        OpenArticle();
        AddRectangle();
        _answer = Enum.Parse<SaveChoice>(answer);

        WithKey(VkControl, () => Key('W'));
        PumpUntil(() => _window.Tabs.Count == tabsLeft);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_asked, Is.EqualTo(["Save the changes to a.pdf?"]));
            Assert.That(SavedKinds(), Has.Length.EqualTo(saved));
        }
    }

    [Test]
    public void CloseWindow_OneOfTwoTabsUnsaved_SavesItAndCloses()
    {
        OpenArticle();
        AddRectangle();
        Open(TestPdf.WithPages(1), "b.pdf");
        var cancelled = SendMessageW(_window.Handle, WmClose, 0, 0);
        var stillThere = IsWindow(_window.Handle);

        _answer = SaveChoice.Save;
        _ = SendMessageW(_window.Handle, WmClose, 0, 0);
        PumpUntil(() => !IsWindow(_window.Handle));

        using (Assert.EnterMultipleScope())
        {
            Assert.That((cancelled, stillThere), Is.EqualTo(((nint)0, true)));
            Assert.That(_asked, Is.EqualTo(["Save the changes to a.pdf?", "Save the changes to a.pdf?"]));
            Assert.That(SavedKinds(), Has.Length.EqualTo(1));
        }
    }

    [Test]
    public void WindowsShutsDown_UnsavedChanges_IsHeldUpAndAsks()
    {
        OpenArticle();
        var before = SendMessageW(_window.Handle, WmQueryEndSession, 0, 0);
        AddRectangle();

        var after = SendMessageW(_window.Handle, WmQueryEndSession, 0, 0);
        PumpUntil(() => _asked.Count > 0);

        Assert.That((before, after), Is.EqualTo(((nint)1, (nint)0)));
    }

    [Test]
    public void FileChanged_WithUnsavedChanges_KeepsThemUntilTheyAreTakenBack()
    {
        OpenArticle();
        var view = _window.View;
        AddRectangle();

        _ = _folder.Write("a.pdf", TestPdf.WithPages(7));
        PumpUntil(() => _window.View!.Notice != null);
        _answer = SaveChoice.Save;
        WithKey(VkControl, () => Key('W'));
        PumpUntil(() => _window.View!.Notice?.StartsWith("Not saved", StringComparison.Ordinal) == true);
        var kept = (_window.View, Notes.On(0).Length);
        WithKey(VkControl, () => Key('Z'));
        PumpUntil(() => _window.View != view && _window.View!.IsSettled);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(kept, Is.EqualTo((view, 1)));
            Assert.That(_window.View!.PageText, Is.EqualTo("1 / 7"));
        }
    }

    [Test]
    public void NotesPanel_ClickAndBin_JumpsSelectsAndDeletes()
    {
        var path = _folder.Write("a.pdf", TestPdf.WithPages(30));
        using (var document = PdfDocument.Open(path))
        {
            document.Edit(2, 20, () =>
            {
                document.Add(new NewAnnotation(AnnotationKind.Note, 20, [new PointF(100, 100)], ToolStyles.Yellow, Text: "Far away"));
                document.Add(new NewAnnotation(AnnotationKind.Rectangle, 2, [new PointF(100, 100), new PointF(200, 200)], ToolStyles.Red, 2));
            });
            Pagelet.Saving.PdfSaver.Save(document);
        }

        _window.Open(path);
        _window.Show();
        PumpUntil(() => _window.View!.IsSettled);
        Key(VkF9);
        Click(ViewCommand.ShowNotes);
        PumpUntil(() => Notes.IsListed);
        var listed = Notes.All.Select(n => n.Page).ToList();

        var row = NoteRow(5, fromRight: 100);
        Drag(row, row);
        PumpUntil(() => _window.View!.IsSettled);
        var shown = (Viewport.CurrentPage, Notes.Selected?.Text);
        var bin = NoteRow(5, fromRight: 25);
        Drag(bin, bin);
        PumpUntil(() => Notes.All.Count == 1);
        Viewport.ScrollTo(0, 0);
        WithKey(VkControl, () => Key('Z'));
        PumpUntil(() => Notes.All.Count == 2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(listed, Is.EqualTo([2, 20]));
            Assert.That(shown, Is.EqualTo((20, "Far away")));
            Assert.That(Viewport.CurrentPage, Is.EqualTo(20));
            Assert.That(_saved!.SidebarPanel, Is.EqualTo(SidebarPanel.Notes));
        }
    }

    [Test]
    public void NotesPanel_ClickOnAPage_FoldsItsNotes()
    {
        Open(TestPdf.Annotated());
        Key(VkF9);
        Click(ViewCommand.ShowNotes);
        PumpUntil(() => Notes.IsListed);
        Pump();
        var all = _window.View!.NoteRows.Count;

        Drag(NoteRow(0, fromRight: 100), NoteRow(0, fromRight: 100));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Notes.All.Select(n => n.Author).Distinct(), Is.EquivalentTo(["Ann", string.Empty]));
            Assert.That(all, Is.EqualTo(Notes.All.Count + 2));
            Assert.That(_window.View!.NoteRows.Count, Is.EqualTo(1));
        }
    }

    [Test]
    public void NotesPanel_NoAnnotations_SaysSo()
    {
        Open(TestPdf.WithPages(2));
        Key(VkF9);
        Click(ViewCommand.ShowNotes);
        PumpUntil(() => Notes.IsListed);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Notes.All, Is.Empty);
            Assert.That(PagePixels().Distinct().Count(), Is.GreaterThan(3));
        }
    }

    [Test]
    public void Rotated_DrawnRectangle_LandsUnderThePointer()
    {
        OpenArticle();
        Click(ViewCommand.RotateRight);
        PumpUntil(() => _window.View!.IsSettled);
        Point from = Middle(-60), to = Middle(60);

        Key('R');
        Drag(from, to);
        WaitForNotes(1);

        var screen = Viewport.ToScreen(0, Notes.On(0)[0].Area);
        screen.Offset(_window.PageArea().Location);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(screen.Left, Is.EqualTo(from.X).Within(3));
            Assert.That(screen.Bottom, Is.EqualTo(to.Y).Within(3));
        }

        Point Middle(int offset)
        {
            var area = _window.PageArea();
            return new Point(area.Left + (area.Width / 2) + offset, area.Top + (area.Height / 2) + offset);
        }
    }

    [Test]
    public void Annotation_Added_CarriesTheNameOfTheWindowsUser()
    {
        OpenArticle();

        AddRectangle();

        Assert.That(Notes.On(0)[0].Author, Is.Not.Empty.And.EqualTo(Account.Name));
    }

    [Test]
    public void NoteOnAnAnnotationOfSomeoneElse_IsASeparateOneWithTheOwnName()
    {
        Open(TestPdf.Annotated());
        PumpUntil(() => Notes.On(0).Length > 0);
        var theirs = Notes.On(0).Single(a => a.Author == "Ann");
        var count = Notes.On(0).Length;
        var edge = OnPage(0, theirs.Area.Left, theirs.Area.Top + 40);

        Drag(edge, edge);
        Click(ViewCommand.EditNote);
        Type("Mine");
        Click(ViewCommand.CloseNote);
        WaitForNotes(count + 1);
        Drag(edge, edge);
        Click(ViewCommand.EditNote);
        Type(" too");
        Click(ViewCommand.CloseNote);
        PumpUntil(() => Notes.On(0).Any(a => a.Text == "Mine too"));

        var mine = Notes.On(0).Single(a => a.Kind == AnnotationKind.Note);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Notes.On(0).Single(a => a.Author == "Ann").Text, Is.EqualTo("Theirs"));
            Assert.That(mine.Author, Is.EqualTo(Account.Name));
            Assert.That(mine.Area.Left, Is.GreaterThan(theirs.Area.Right));
            Assert.That(Notes.On(0), Has.Length.EqualTo(count + 1));
        }
    }

    [Test]
    public void NoteOfSomeoneElse_Clicked_IsOnlyShown()
    {
        OpenArticle();
        Key('N');
        Drag(OnPage(0, 400, 300), OnPage(0, 400, 300));
        Type("First");
        Click(ViewCommand.CloseNote);
        WaitForNotes(1);
        Key((int)VkEscape);
        Click(ViewCommand.Options);
        Click(ViewCommand.EditAuthor);
        Type("Bob");
        _ = SendMessageW(Editor, WmKeyDown, VkReturn, 0);
        Key((int)VkEscape);
        var icon = OnPage(0, 410, 310);

        Drag(icon, icon);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Notes.Selected?.Text, Is.EqualTo("First"));
            Assert.That(_window.BarItems.Select(i => i.Command), Has.None.EqualTo(ViewCommand.CloseNote));
            Assert.That(_window.BarItems.Single(i => i.Command == ViewCommand.EditNote).Tip, Is.EqualTo("Add your note"));
        }
    }

    private void AddRectangle()
    {
        Key('R');
        Drag(OnPage(0, 300, 300), OnPage(0, 400, 360));
        WaitForNotes(1);
        Key((int)VkEscape);
        PumpUntil(() => _window.View!.IsSettled);
    }

    private void EnterWidth(string points)
    {
        Click(ViewCommand.EditWidth);
        Type(points);
        _ = SendMessageW(Editor, WmKeyDown, VkReturn, 0);
    }

    private void WaitForNotes(int count) => PumpUntil(() => Notes.On(0).Length == count && _window.View!.IsSettled && Notes.Draft == null);

    private AnnotationKind[] SavedKinds()
    {
        using var document = PdfDocument.Open(FilePath);
        return [.. document.ReadAnnotations(0).Select(a => a.Kind)];
    }

    private Point NoteRow(int row, int fromRight)
    {
        var rows = _window.View!.NoteRows;
        var top = _window.PageArea().Top + (int)(38 * DpiScale);
        return new Point(_window.PageArea().Left - (int)(fromRight * DpiScale), top + rows.Top(row) + (rows.RowHeight / 2));
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindow(nint window);
}