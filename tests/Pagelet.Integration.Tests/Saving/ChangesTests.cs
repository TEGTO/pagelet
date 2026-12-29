using Pagelet.Annotations;
using Pagelet.Document;
using Pagelet.Saving;
using Pagelet.Tests.Shared;
using System.Drawing;

namespace Pagelet.Integration.Tests.Saving;

public sealed class ChangesTests
{
    private const string Password = "secret";

    private TempFolder _folder = null!;

    private static IEnumerable<TestCaseData> Kinds()
    {
        yield return new TestCaseData(TestPdf.WithPages(3, withContents: true), null).SetArgDisplayNames("plain", "no password");
        yield return new TestCaseData((byte[])[.. "junk before the header\n"u8, .. TestPdf.WithPages(3)], null).SetArgDisplayNames("junk first", "no password");
        yield return new TestCaseData(File.ReadAllBytes(Path.Combine(TestContext.CurrentContext.TestDirectory, "Pdfs", "aes256.pdf")), Password).SetArgDisplayNames("encrypted", "password");
    }

    [SetUp]
    public void SetUp() => _folder = new TempFolder();

    [TearDown]
    public void TearDown() => _folder.Dispose();

    [TestCaseSource(nameof(Kinds))]
    public void ReadChanges_AfterEveryEditUndoAndRedo_AlwaysHoldsTheStateThen(byte[] content, string? password)
    {
        var path = _folder.Write("a.pdf", content);
        using var document = PdfDocument.Open(path, password);
        var none = document.ReadChanges().Length;
        var seen = new List<string>();
        var expected = new List<string>();

        for (var i = 1; i <= 4; i++)
        {
            Add(document, $"Note {i}");
            Note();
        }

        _ = document.Undo(redo: false);
        Note();
        _ = document.Undo(redo: false);
        Note();
        _ = document.Undo(redo: true);
        Note();
        document.Edit(0, 0, () => document.AddBookmark("Mark", 0, 0));
        Note();
        var sizes = Enumerable.Range(0, 5).Select(_ => document.ReadChanges().Length).Distinct().Count();
        var steps = Enumerable.Range(0, 10).TakeWhile(_ => document.Undo(redo: false) != null).Count();

        using (Assert.EnterMultipleScope())
        {
            Assert.That((none, steps), Is.EqualTo((0, 4)));
            Assert.That(seen, Is.EqualTo(expected));
            Assert.That(sizes, Is.EqualTo(1));
            Assert.That(document.ReadChanges(), Is.Empty);
            Assert.That(document.EditState, Is.EqualTo((false, true)));
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(content));
        }

        void Note()
        {
            expected.Add(State(document));
            using var again = PdfDocument.Open(path, password, document.ReadChanges());
            seen.Add($"{(again.CanSaveIncrementally ? "" : "damaged ")}{State(again)}");
        }
    }

    [TestCaseSource(nameof(Kinds))]
    public void ReadChanges_OfSeveralSessions_AddUpAndCanBeSaved(byte[] content, string? password)
    {
        var path = _folder.Write("a.pdf", content);
        byte[] changes = [];
        foreach (var text in new[] { "One", "Two", "Three" })
        {
            using var session = PdfDocument.Open(path, password, changes);
            Add(session, text);
            changes = session.ReadChanges();
        }

        using (var last = PdfDocument.Open(path, password, changes))
        {
            PdfSaver.Save(last, password);
        }

        using var saved = PdfDocument.Open(path, password);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(State(saved), Is.EqualTo("One|Two|Three;"));
            Assert.That(File.ReadAllBytes(path).AsSpan(0, content.Length).SequenceEqual(content), Is.True);
            Assert.That(saved.CanSaveIncrementally, Is.True);
        }
    }

    [Test]
    public void SaveCopy_OriginalDeleted_HoldsEverything()
    {
        var path = _folder.Write("a.pdf", TestPdf.WithPages(2));
        var copy = Path.Combine(_folder.Path, "копія.pdf");
        using var document = PdfDocument.Open(path);
        Add(document, "Kept");
        File.Delete(path);

        PdfSaver.SaveCopy(document, copy);
        Add(document, "More");

        using var saved = PdfDocument.Open(copy);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(State(saved), Is.EqualTo("Kept;"));
            Assert.That(State(document), Is.EqualTo("Kept|More;"));
            Assert.That(Directory.GetFiles(_folder.Path), Is.EqualTo([copy]));
        }
    }

    [Test]
    public void SaveCopy_OriginalOverwrittenInPlace_ThrowsAndLeavesNoCopy()
    {
        var path = _folder.Write("a.pdf", TestPdf.WithPages(2));
        using var document = PdfDocument.Open(path);
        Add(document, "Lost");
        File.WriteAllBytes(path, TestPdf.WithPages(5));

        Assert.That(() => PdfSaver.SaveCopy(document, Path.Combine(_folder.Path, "b.pdf")), Throws.TypeOf<PdfException>());
        Assert.That(Directory.GetFiles(_folder.Path), Is.EqualTo([path]));
    }

    [Test]
    public void SaveCopy_OntoItself_IsRefused()
    {
        var path = _folder.Write("a.pdf", TestPdf.WithPages(1));
        using var document = PdfDocument.Open(path);

        Assert.That(() => PdfSaver.SaveCopy(document, path.ToUpperInvariant()), Throws.TypeOf<PdfException>());
    }

    [Test]
    public void Rewrite_DamagedFile_IsRepairedAndTheOpenOneStaysUsable()
    {
        var damaged = TestPdf.WithPages(2)[..^200];
        var path = _folder.Write("a.pdf", damaged);
        var copy = Path.Combine(_folder.Path, "b.pdf");
        using var document = PdfDocument.Open(path);
        Add(document, "One");

        PdfSaver.SaveCopy(document, copy);
        _ = document.Undo(redo: false);
        _ = document.Undo(redo: true);
        _ = document.Undo(redo: false);
        Add(document, "Two");
        PdfSaver.Save(document);

        using var first = PdfDocument.Open(copy);
        using var second = PdfDocument.Open(path);
        using (Assert.EnterMultipleScope())
        {
            Assert.That((State(first), State(second)), Is.EqualTo(("One;", "Two;")));
            Assert.That((first.CanSaveIncrementally, second.CanSaveIncrementally), Is.EqualTo((true, true)));
        }
    }

    [Test]
    public void Save_FileLockedByAnotherProgram_LeavesItAloneAndCleansUp()
    {
        var content = TestPdf.WithPages(2);
        var path = _folder.Write("a.pdf", content);
        using var document = PdfDocument.Open(path);
        Add(document, "One");

        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.That(() => PdfSaver.Save(document), Throws.InstanceOf<IOException>());
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(content));
            Assert.That(Directory.GetFiles(_folder.Path), Is.EqualTo([path]));
        }

        PdfSaver.Save(document);
        using var saved = PdfDocument.Open(path);
        Assert.That(State(saved), Is.EqualTo("One;"));
    }

    [Test]
    public void Save_CopyCannotBeReadBack_LeavesTheFileAlone()
    {
        var content = File.ReadAllBytes(Path.Combine(TestContext.CurrentContext.TestDirectory, "Pdfs", "aes256.pdf"));
        var path = _folder.Write("a.pdf", content);
        using var document = PdfDocument.Open(path, Password);
        Add(document, "One");

        Assert.That(() => PdfSaver.Save(document, "wrong"), Throws.TypeOf<PdfException>());
        using (Assert.EnterMultipleScope())
        {
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(content));
            Assert.That(Directory.GetFiles(_folder.Path), Is.EqualTo([path]));
        }
    }

    [Test]
    public void Bookmarks_AddRenameDelete_LeaveThePdfsOwnEntriesAlone()
    {
        using var document = PdfDocument.Open(_folder.Write("a.pdf", TestPdf.WithPages(3, withContents: true)));
        var own = document.ReadContents();
        document.Edit(0, 0, () => document.AddBookmark("Second", 1, 100));
        document.Edit(0, 0, () => document.AddBookmark("Third\n", 2, 0));
        document.Edit(0, 0, () => document.AddBookmark("First", 0, 50));
        var added = document.ReadBookmarks();

        document.Edit(0, 0, () => document.RenameBookmark(added[1].Id, "Третя"));
        document.Edit(0, 0, () => document.DeleteBookmark(added[0].Id));
        var changed = document.ReadBookmarks();
        foreach (var bookmark in changed)
        {
            document.Edit(0, 0, () => document.DeleteBookmark(bookmark.Id));
        }

        var afterAll = document.ReadContents();
        _ = document.Undo(redo: false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(added.Select(b => (b.Title.TrimEnd(), b.Page, b.Y)), Is.EqualTo([("Second", 1, 100f), ("Third", 2, 0f), ("First", 0, 50f)]));
            Assert.That(changed.Select(b => b.Title), Is.EqualTo(["Третя", "First"]));
            Assert.That(afterAll, Is.EqualTo(own));
            Assert.That(document.ReadBookmarks().Select(b => b.Title), Is.EqualTo(["First"]));
            Assert.That(() => document.DeleteBookmark(9999), Throws.TypeOf<PdfException>());
        }
    }

    [Test]
    public void IsSigned_SignedOrOnlyPreparedForIt_TellsThemApart()
    {
        using var signed = PdfDocument.Open(_folder.Write("a.pdf", TestPdf.WithSignature(isSigned: true)));
        using var prepared = PdfDocument.Open(_folder.Write("b.pdf", TestPdf.WithSignature(isSigned: false)));
        using var plain = PdfDocument.Open(_folder.Write("c.pdf", TestPdf.WithPages(1)));

        Assert.That((signed.IsSigned, prepared.IsSigned, plain.IsSigned), Is.EqualTo((true, false, false)));
    }

    private static void Add(PdfDocument document, string text) =>
        document.Edit(0, 0, () => document.Add(new NewAnnotation(AnnotationKind.Note, 0, [new PointF(100, 100)], ToolStyles.Yellow, Text: text)));

    private static string State(PdfDocument document) =>
        $"{string.Join('|', document.ReadAnnotations(0).Select(a => a.Text))};{string.Join('|', document.ReadBookmarks().Select(b => b.Title))}";
}