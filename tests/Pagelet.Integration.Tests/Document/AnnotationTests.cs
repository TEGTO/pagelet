using System.Drawing;
using System.Text;
using Pagelet.Annotations;
using Pagelet.Document;
using Pagelet.Saving;
using Pagelet.Tests.Shared;

namespace Pagelet.Integration.Tests.Document;

public sealed class AnnotationTests
{
    private const string Text = "Перший\nsecond";
    private static readonly PointF[] Corners = [new(100, 200), new(300, 260)];

    private TempFolder _folder = null!;

    [SetUp]
    public void SetUp() => _folder = new TempFolder();

    [TearDown]
    public void TearDown() => _folder.Dispose();

    [TestCase(nameof(AnnotationKind.Note))]
    [TestCase(nameof(AnnotationKind.Highlight))]
    [TestCase(nameof(AnnotationKind.Underline))]
    [TestCase(nameof(AnnotationKind.StrikeOut))]
    [TestCase(nameof(AnnotationKind.Squiggly))]
    [TestCase(nameof(AnnotationKind.Pen))]
    [TestCase(nameof(AnnotationKind.TextBox))]
    [TestCase(nameof(AnnotationKind.Rectangle))]
    [TestCase(nameof(AnnotationKind.FilledRectangle))]
    [TestCase(nameof(AnnotationKind.Arrow))]
    public void Add_EachKind_IsReadBackAfterSavingAndDrawn(string name)
    {
        var kind = Enum.Parse<AnnotationKind>(name);
        var path = _folder.Write("a.pdf", TestPdf.WithPages(1));
        using (var document = PdfDocument.Open(path))
        {
            Add(document, kind);
            PdfSaver.Save(document);
        }

        using var saved = PdfDocument.Open(path);
        var annotation = saved.ReadAnnotations(0).Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(annotation.Kind, Is.EqualTo(kind));
            Assert.That(annotation.Color, Is.EqualTo(ToolStyles.Red));
            Assert.That(annotation.Text, Is.EqualTo(Text));
            Assert.That(annotation.Width, Is.EqualTo(kind.HasWidth() ? New(kind).Width : annotation.Width));
            Assert.That(annotation.Area.Location.X, Is.EqualTo(100).Within(15));
            Assert.That(annotation.Area.Location.Y, Is.EqualTo(200).Within(12));
            Assert.That(Colored(saved), Is.GreaterThan(20));
        }
    }

    [TestCase(nameof(AnnotationKind.Note))]
    [TestCase(nameof(AnnotationKind.Pen))]
    [TestCase(nameof(AnnotationKind.TextBox))]
    [TestCase(nameof(AnnotationKind.Rectangle))]
    [TestCase(nameof(AnnotationKind.FilledRectangle))]
    [TestCase(nameof(AnnotationKind.Arrow))]
    public void Move_EachMovableKind_ShiftsItsArea(string name)
    {
        var kind = Enum.Parse<AnnotationKind>(name);
        using var document = PdfDocument.Open(_folder.Write("a.pdf", TestPdf.WithPages(1)));
        Add(document, kind);
        var before = document.ReadAnnotations(0).Single();

        document.Edit(0, 0, () => document.Move(before, new SizeF(50, 30)));

        var after = document.ReadAnnotations(0).Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(after.Id, Is.EqualTo(before.Id));
            Assert.That(after.Area.X, Is.EqualTo(before.Area.X + 50).Within(0.5));
            Assert.That(after.Area.Y, Is.EqualTo(before.Area.Y + 30).Within(0.5));
            Assert.That(after.Area.Width, Is.EqualTo(before.Area.Width).Within(0.5));
        }
    }

    [TestCase(nameof(AnnotationKind.Pen))]
    [TestCase(nameof(AnnotationKind.TextBox))]
    [TestCase(nameof(AnnotationKind.Rectangle))]
    [TestCase(nameof(AnnotationKind.FilledRectangle))]
    public void Change_AreaOfEachResizableKind_FillsTheNewArea(string name)
    {
        using var document = PdfDocument.Open(_folder.Write("a.pdf", TestPdf.WithPages(1)));
        Add(document, Enum.Parse<AnnotationKind>(name));
        var wanted = new RectangleF(50, 100, 300, 200);

        document.Edit(0, 0, () => document.Change(document.ReadAnnotations(0)[0], area: wanted));

        var area = document.ReadAnnotations(0).Single().Area;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(area.Left, Is.EqualTo(wanted.Left).Within(4));
            Assert.That(area.Top, Is.EqualTo(wanted.Top).Within(4));
            Assert.That(area.Right, Is.EqualTo(wanted.Right).Within(4));
            Assert.That(area.Bottom, Is.EqualTo(wanted.Bottom).Within(4));
        }
    }

    [Test]
    public void Change_ColorOfAFilledRectangle_RecolorsAllOfIt()
    {
        using var document = PdfDocument.Open(_folder.Write("a.pdf", TestPdf.WithPages(1)));
        Add(document, AnnotationKind.FilledRectangle);
        var red = Colored(document);

        document.Edit(0, 0, () => document.Change(document.ReadAnnotations(0)[0], color: ToolStyles.Black));

        var changed = document.ReadAnnotations(0).Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(red, Is.GreaterThan(5000));
            Assert.That(Colored(document), Is.Zero);
            Assert.That((changed.Kind, changed.Color), Is.EqualTo((AnnotationKind.FilledRectangle, ToolStyles.Black)));
        }
    }

    [Test]
    public void Add_Arrow_HasAnOpenHead()
    {
        var path = _folder.Write("a.pdf", TestPdf.WithPages(1));
        using (var document = PdfDocument.Open(path))
        {
            Add(document, AnnotationKind.Arrow);
            PdfSaver.Save(document);
        }

        Assert.That(File.ReadAllText(path), Does.Contain("/OpenArrow").And.Not.Contain("/ClosedArrow"));
    }

    [Test]
    public void Arrow_AddedThenMoved_KeepsRoundEnds()
    {
        using var document = PdfDocument.Open(_folder.Write("a.pdf", TestPdf.WithPages(1)));

        document.Edit(0, 0, () => document.Add(New(AnnotationKind.Arrow) with { Points = [new(200, 400), new(400, 400)], Width = 20 }));
        var added = LeftmostRed(document, 400);
        document.Edit(0, 0, () => document.Move(document.ReadAnnotations(0)[0], new SizeF(50, 0)));
        var moved = LeftmostRed(document, 400);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(added, Is.EqualTo(190).Within(1));
            Assert.That(moved, Is.EqualTo(240).Within(1));
        }
    }

    [Test]
    public void Change_AreaOfAnArrow_MovesItsEnds()
    {
        using var document = PdfDocument.Open(_folder.Write("a.pdf", TestPdf.WithPages(1)));
        Add(document, AnnotationKind.Arrow);

        document.Edit(0, 0, () => document.Change(document.ReadAnnotations(0)[0], area: new RectangleF(300, 200, -100, 50)));

        Assert.That(document.ReadAnnotations(0).Single().Lines, Is.EqualTo(new PointF[][] { [new(300, 200), new(200, 250)] }));
    }

    [Test]
    public void Add_WithAnAuthor_WritesThatName()
    {
        using var document = PdfDocument.Open(_folder.Write("a.pdf", TestPdf.WithPages(1)));

        document.Edit(0, 0, () => document.Add(New(AnnotationKind.Note) with { Author = "Ann Example" }));

        Assert.That(document.ReadAnnotations(0).Single().Author, Is.EqualTo("Ann Example"));
    }

    [Test]
    public void Change_ColorTextAndArea_KeepsTheRest()
    {
        using var document = PdfDocument.Open(_folder.Write("a.pdf", TestPdf.WithPages(1)));
        Add(document, AnnotationKind.TextBox);

        document.Edit(0, 0, () => document.Change(document.ReadAnnotations(0)[0], color: 0xFF3B8EEA));
        document.Edit(0, 0, () => document.Change(document.ReadAnnotations(0)[0], text: "", area: new RectangleF(100, 200, 200, 90)));

        var changed = document.ReadAnnotations(0).Single();
        Assert.That((changed.Color, changed.Text, changed.Area.Height), Is.EqualTo((0xFF3B8EEA, "", 90f)));
    }

    [Test]
    public void Undo_SeveralSteps_GoesBackAndForthThroughAllOfThem()
    {
        using var document = PdfDocument.Open(_folder.Write("a.pdf", TestPdf.WithPages(3)));
        var untouched = (document.EditState, document.Undo(redo: false));
        document.Edit(1, 2, () =>
        {
            document.Add(New(AnnotationKind.Rectangle) with { Page = 1 });
            document.Add(New(AnnotationKind.Rectangle) with { Page = 2 });
        });
        document.Edit(1, 1, () => document.Change(document.ReadAnnotations(1)[0], color: ToolStyles.Black));
        document.Edit(1, 1, () => document.Delete(document.ReadAnnotations(1)[0]));
        List<(int, uint?, int)> seen = [See()];

        foreach (var redo in new[] { false, false, false, true, true, true })
        {
            document.Undo(redo);
            Render(document, 1);
            seen.Add(See());
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(untouched, Is.EqualTo(((false, false), ((int, int)?)null)));
            Assert.That(seen, Is.EqualTo(new List<(int, uint?, int)>
            {
                (0, null, 1), (1, ToolStyles.Black, 1), (1, ToolStyles.Red, 1), (0, null, 0), (1, ToolStyles.Red, 1), (1, ToolStyles.Black, 1), (0, null, 1),
            }));
            Assert.That(document.EditState, Is.EqualTo((true, false)));
            Assert.That(document.Undo(redo: true), Is.Null);
        }

        (int, uint?, int) See() => (document.ReadAnnotations(1).Length, document.ReadAnnotations(1).FirstOrDefault()?.Color, document.ReadAnnotations(2).Length);
    }

    [Test]
    public void Edit_FailsHalfway_ChangesNothingAndCanBeRepeated()
    {
        using var document = PdfDocument.Open(_folder.Write("a.pdf", TestPdf.WithPages(1)));
        Add(document, AnnotationKind.Note);
        var note = document.ReadAnnotations(0)[0];

        void Fail()
        {
            document.Add(New(AnnotationKind.Pen));
            document.Delete(note with { Id = 9999 });
        }

        Assert.That(() => document.Edit(0, 0, Fail), Throws.TypeOf<PdfException>());
        var afterFailure = document.ReadAnnotations(0).Length;
        Add(document, AnnotationKind.Pen);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(afterFailure, Is.EqualTo(1));
            Assert.That(document.ReadAnnotations(0), Has.Length.EqualTo(2));
        }
    }

    [Test]
    public void Save_AfterUndo_LeavesOutWhatWasTakenBack()
    {
        var path = _folder.Write("a.pdf", TestPdf.WithPages(1));
        using (var document = PdfDocument.Open(path))
        {
            Add(document, AnnotationKind.Note);
            Add(document, AnnotationKind.Arrow);
            document.Undo(redo: false);
            PdfSaver.Save(document);
        }

        using var saved = PdfDocument.Open(path);
        Assert.That(saved.ReadAnnotations(0).Select(a => a.Kind), Is.EqualTo([AnnotationKind.Note]));
    }

    [Test]
    public void Save_FileChangedByAnotherProgram_ThrowsAndLeavesTheirsAlone()
    {
        var path = _folder.Write("a.pdf", TestPdf.WithPages(1));
        using var document = PdfDocument.Open(path);
        Add(document, AnnotationKind.Note);
        var theirs = TestPdf.WithPages(5);
        File.WriteAllBytes(path, theirs);

        Assert.That(() => PdfSaver.Save(document), Throws.TypeOf<PdfException>());
        Assert.That(File.ReadAllBytes(path), Is.EqualTo(theirs));
    }

    [Test]
    public void ReadAnnotations_FromOtherPrograms_TellsApartWhatCanBeEdited()
    {
        using var document = PdfDocument.Open(_folder.Write("a.pdf", TestPdf.Annotated()));

        var kinds = document.ReadAnnotations(0).Select(a => (a.Kind, a.Text));

        Assert.That(kinds, Is.EqualTo(
        [
            (AnnotationKind.Rectangle, "Theirs"), (AnnotationKind.Other, "Locked"), (AnnotationKind.Other, "Circle"), (AnnotationKind.Other, "Inline"),
        ]));
    }

    private static NewAnnotation New(AnnotationKind kind) => new(kind, 0, Corners, ToolStyles.Red, kind == AnnotationKind.TextBox ? 16 : 3, Text);

    private static void Add(PdfDocument document, AnnotationKind kind) => document.Edit(0, 0, () => document.Add(New(kind)));

    private static uint[] Render(PdfDocument document, int page)
    {
        var pixels = new uint[612 * 792];
        document.Render(new PageView(page, 1, 0, false, new Rectangle(0, 0, 612, 792)), pixels);
        return pixels;
    }

    private static int LeftmostRed(PdfDocument document, int y) => Array.FindIndex(Render(document, 0), y * 612, IsRed) - (y * 612);

    private static int Colored(PdfDocument document) => Render(document, 0).Count(IsRed);

    private static bool IsRed(uint pixel) => ((pixel >> 16) & 0xFF) > (pixel & 0xFF) + 60;
}