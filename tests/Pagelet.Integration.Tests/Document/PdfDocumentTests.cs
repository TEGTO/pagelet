using System.Drawing;
using Pagelet.Document;
using Pagelet.Tests.Shared;

namespace Pagelet.Integration.Tests.Document;

public sealed class PdfDocumentTests
{
    private const uint White = 0xFFFFFFFF;

    private TempFolder _folder = null!;

    [SetUp]
    public void SetUp() => _folder = new TempFolder();

    [TearDown]
    public void TearDown() => _folder.Dispose();

    [Test]
    public void Open_ValidFile_ReadsPagesSizeTextAndContents()
    {
        using var document = PdfDocument.Open(_folder.Write("a.pdf", TestPdf.WithPages(3, "hello", withContents: true)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(document.PageCount, Is.EqualTo(3));
            Assert.That(document.PageSize(0), Is.EqualTo(new SizeF(612, 792)));
            Assert.That(document.PageText(1), Does.Contain("Page 2").And.Contain("hello"));
            Assert.That(document.Contents(), Is.EqualTo("Chapter 1\n"));
            Assert.That(document.CanAnnotate, Is.True);
        }
    }

    [Test]
    public void Open_NonAsciiPath_Works()
    {
        using var document = PdfDocument.Open(_folder.Write("звіт 日本.pdf", TestPdf.WithPages(1)));

        Assert.That(document.PageCount, Is.EqualTo(1));
    }

    [Test]
    public void Open_FileStaysOpen_CanStillBeReplacedAndDeleted()
    {
        var path = _folder.Write("a.pdf", TestPdf.WithPages(1));
        using var document = PdfDocument.Open(path);

        Assert.That(() => File.Delete(path), Throws.Nothing);
    }

    [Test]
    public void Open_NotAPdf_ThrowsInsteadOfExitingTheProcess() =>
        Assert.That(() => PdfDocument.Open(_folder.Write("a.pdf", [1, 2, 3])), Throws.TypeOf<PdfException>());

    [Test]
    public void Open_MissingFile_Throws() =>
        Assert.That(() => PdfDocument.Open(Path.Combine(_folder.Path, "none.pdf")), Throws.TypeOf<PdfException>());

    [Test]
    public void PageSize_PageOutOfRange_Throws()
    {
        using var document = PdfDocument.Open(_folder.Write("a.pdf", TestPdf.WithPages(1)));

        Assert.That(() => document.PageSize(5), Throws.TypeOf<PdfException>());
    }

    [Test]
    public void Open_TruncatedFile_IsRepairedAndNotSavableIncrementally()
    {
        var content = TestPdf.WithPages(2);
        using var document = PdfDocument.Open(_folder.Write("a.pdf", content[..^200]));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(document.PageCount, Is.EqualTo(2));
            Assert.That(document.CanSaveIncrementally, Is.False);
        }
    }

    [TestCase(0, 612, 792)]
    [TestCase(90, 792, 612)]
    [TestCase(180, 612, 792)]
    [TestCase(270, 792, 612)]
    public void Render_AnyRotation_DrawsTheTextInsideThePage(int rotation, int width, int height)
    {
        using var document = PdfDocument.Open(_folder.Write("a.pdf", TestPdf.WithPages(1)));

        var pixels = Render(document, rotation, new Size(width, height));

        Assert.That(pixels.Count(p => p != White), Is.InRange(200, 10_000));
    }

    [Test]
    public void Render_FontNotEmbedded_DrawsGlyphsFromAWindowsFont()
    {
        using var document = PdfDocument.Open(_folder.Write("a.pdf", TestPdf.WithFontNotEmbedded()));
        Assert.That(Render(document, 0, new Size(612, 792)).Count(p => p != White), Is.InRange(4_000, 20_000));
    }

    private static uint[] Render(PdfDocument document, int rotation, Size size)
    {
        var pixels = new uint[size.Width * size.Height];
        document.Render(0, scale: 1, rotation, pixels, size);
        return pixels;
    }
}