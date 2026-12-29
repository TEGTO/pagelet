using System.Drawing;
using Pagelet.Annotations;
using Pagelet.Document;
using Pagelet.Saving;
using Pagelet.Tests.Shared;

namespace Pagelet.Integration.Tests.Saving;

public sealed class PdfSaverTests
{
    private const string Password = "secret";

    private TempFolder _folder = null!;

    [SetUp]
    public void SetUp() => _folder = new TempFolder();

    [TearDown]
    public void TearDown() => _folder.Dispose();

    [Test]
    public void Save_BookmarksAndAnnotations_AreAppendedAndReadBack()
    {
        var original = TestPdf.WithPages(2, withContents: true);
        var path = _folder.Write("a.pdf", original);

        SaveAllKinds(path);

        AssertSaved(path, original, "Chapter 1\nMy bookmarks\n\tFirst\n\tSecond\n");
    }

    [Test]
    public void Save_EncryptedDocument_StaysEncryptedAndKeepsChanges()
    {
        var original = File.ReadAllBytes(Path.Combine(TestContext.CurrentContext.TestDirectory, "Pdfs", "aes256.pdf"));
        var path = _folder.Write("a.pdf", original);

        SaveAllKinds(path, Password);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => PdfDocument.Open(path), Throws.TypeOf<PdfException>().With.Property(nameof(PdfException.PasswordNeeded)).True);
            AssertSaved(path, original, "My bookmarks\n\tFirst\n\tSecond\n", Password);
        }
    }

    [Test]
    public void Save_SecondTime_ReusesTheBookmarkGroup()
    {
        var path = _folder.Write("a.pdf", TestPdf.WithPages(1));
        foreach (var title in new[] { "One", "Two" })
        {
            using var document = PdfDocument.Open(path);
            document.AddBookmark(title, 0, 0);
            PdfSaver.Save(document);
        }

        using var saved = PdfDocument.Open(path);
        Assert.That(Contents(saved), Is.EqualTo("My bookmarks\n\tOne\n\tTwo\n"));
    }

    [Test]
    public void Save_DamagedDocument_ThrowsAndLeavesTheFileAlone()
    {
        var damaged = TestPdf.WithPages(2)[..^200];
        var path = _folder.Write("a.pdf", damaged);
        using var document = PdfDocument.Open(path);
        document.AddBookmark("One", 0, 0);

        Assert.That(() => PdfSaver.Save(document), Throws.TypeOf<PdfException>());
        AssertOnlyOriginalLeft(path, damaged);
    }

    [Test]
    public void Save_ReadOnlyFile_ThrowsAndLeavesTheFileAlone()
    {
        var original = TestPdf.WithPages(1);
        var path = _folder.Write("a.pdf", original);
        using var document = PdfDocument.Open(path);
        document.AddBookmark("One", 0, 0);
        File.SetAttributes(path, FileAttributes.ReadOnly);

        try
        {
            Assert.That(() => PdfSaver.Save(document), Throws.InstanceOf<UnauthorizedAccessException>());
        }
        finally
        {
            File.SetAttributes(path, FileAttributes.Normal);
        }

        AssertOnlyOriginalLeft(path, original);
    }

    private static void SaveAllKinds(string path, string? password = null)
    {
        using var document = PdfDocument.Open(path, password);
        document.Add(new NewAnnotation(AnnotationKind.Note, 0, [new PointF(400, 100)], ToolStyles.Yellow, Text: "Нотатка: note text"));
        document.Add(new NewAnnotation(AnnotationKind.TextBox, 0, [new PointF(72, 200), new PointF(372, 240)], ToolStyles.Red, Text: "Text box, Текст"));
        document.Add(new NewAnnotation(AnnotationKind.Arrow, 0, [new PointF(100, 400), new PointF(300, 300)], ToolStyles.Red, 2));
        document.Add(new NewAnnotation(AnnotationKind.Highlight, 0, [new PointF(70, 70), new PointF(170, 100)], ToolStyles.Yellow));
        document.AddBookmark("First", 0, 0);
        document.AddBookmark("Second", 1, 100);
        PdfSaver.Save(document, password);
    }

    private static void AssertSaved(string path, byte[] original, string contents, string? password = null)
    {
        using var saved = PdfDocument.Open(path, password);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(File.ReadAllBytes(path).AsSpan(0, original.Length).SequenceEqual(original), Is.True);
            Assert.That(saved.ReadAnnotations(0), Has.Length.EqualTo(4));
            Assert.That(saved.ReadAnnotations(1), Is.Empty);
            Assert.That(Contents(saved), Is.EqualTo(contents));
        }
    }

    private static string Contents(PdfDocument document) =>
        string.Concat(document.ReadContents().Select(e => $"{new string('\t', e.Level)}{e.Title}\n"));

    private void AssertOnlyOriginalLeft(string path, byte[] original)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(original));
            Assert.That(Directory.GetFiles(_folder.Path), Has.Length.EqualTo(1));
        }
    }
}