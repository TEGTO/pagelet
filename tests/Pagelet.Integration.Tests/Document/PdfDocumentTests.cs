using Pagelet.Document;
using Pagelet.Navigation;
using Pagelet.Tests.Shared;
using Pagelet.Viewer;
using System.Drawing;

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
            Assert.That(Sizes(document), Is.All.EqualTo(new SizeF(612, 792)));
            Assert.That(document.ReadPageText(1)!.Letters, Does.Contain("Page 2").And.Contain("hello"));
            Assert.That(document.ReadContents(), Is.EqualTo([new ContentsEntry(0, "Chapter 1", 0, PointF.Empty, IsOpen: false)]));
            Assert.That(document.CanAnnotate, Is.True);
        }
    }

    [Test]
    public void ReadPageLinks_EachKind_KeepsTargetsAndAddresses()
    {
        using var document = PdfDocument.Open(_folder.Write("a.pdf", TestPdf.Article()));

        var links = document.ReadPageLinks(0);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(links[0].Page, Is.EqualTo(2));
            Assert.That(links[0].Target.Y, Is.EqualTo(292).Within(0.1));
            Assert.That(links[0].Area, Is.EqualTo(new RectangleF(72, 52, 100, 20)));
            Assert.That(links[1].Address, Is.EqualTo("https://example.com/a"));
            Assert.That(links.Select(l => l.IsSafe), Is.EqualTo([true, true, false, false]));
            Assert.That(document.ReadPageLinks(1), Is.Empty);
        }
    }

    [Test]
    public void ReadPageText_Letters_LieWhereThePageShowsThem()
    {
        using var document = PdfDocument.Open(_folder.Write("a.pdf", TestPdf.WithPages(1)));

        var text = document.ReadPageText(0)!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(text.Contains(new PointF(80, 85)), Is.True);
            Assert.That(text.Contains(new PointF(80, 60)), Is.False);
            Assert.That(text.Copy(text.WordAt(new PointF(80, 85))), Is.EqualTo("Page"));
        }
    }

    [Test]
    public void ReadPageText_PageOfLinesOnly_HasNoText()
    {
        using var document = PdfDocument.Open(_folder.Write("a.pdf", TestPdf.Drawing()));

        Assert.That(document.ReadPageText(0)!.Letters, Is.Empty);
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
    public void ReadPageSizes_PageOutOfRange_Throws()
    {
        using var document = PdfDocument.Open(_folder.Write("a.pdf", TestPdf.WithPages(1)));

        Assert.That(() => document.ReadPageSizes(5, new SizeF[1]), Throws.TypeOf<ArgumentOutOfRangeException>());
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

    [Test]
    public void Render_DarkPages_KeepsPicturesButDarkensPaperAndText()
    {
        using var document = PdfDocument.Open(_folder.Write("a.pdf", TestPdf.Mixed()));
        var pixels = new uint[612 * 792];

        _ = document.Render(new PageView(0, 1, 0, Dark: true, new Rectangle(0, 0, 612, 792)), pixels);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(pixels[(300 * 612) + 150], Is.EqualTo(0xFFFF0000));
            Assert.That(pixels[0], Is.EqualTo(Palette.DarkPaper));
            Assert.That(pixels, Has.Some.EqualTo(0xFFE4E4E4));
        }
    }

    [Test]
    public void Render_DarkScan_DarkensThePictureBecauseItIsThePaper()
    {
        using var document = PdfDocument.Open(_folder.Write("a.pdf", TestPdf.Mixed()));
        var pixels = new uint[100 * 100];

        _ = document.Render(new PageView(1, 1, 0, Dark: true, new Rectangle(300, 300, 100, 100)), pixels);

        Assert.That(pixels, Is.All.EqualTo(Palette.DarkPaper));
    }

    [Test]
    public void Render_PieceOfAPage_MatchesTheSamePartOfTheWholePage()
    {
        using var document = PdfDocument.Open(_folder.Write("a.pdf", TestPdf.WithPages(1)));
        var whole = Render(document, 0, new Size(612, 792));
        var piece = new uint[100 * 40];

        _ = document.Render(new PageView(0, 1, 0, Dark: false, new Rectangle(70, 65, 100, 40)), piece);

        Assert.That(piece, Is.EqualTo(Enumerable.Range(0, 40).SelectMany(y => whole.Skip(((65 + y) * 612) + 70).Take(100))));
    }

    private static SizeF[] Sizes(PdfDocument document)
    {
        var sizes = new SizeF[document.PageCount];
        document.ReadPageSizes(0, sizes);
        return sizes;
    }

    private static uint[] Render(PdfDocument document, int rotation, Size size)
    {
        var pixels = new uint[size.Width * size.Height];
        _ = document.Render(new PageView(0, 1, rotation, Dark: false, new Rectangle(Point.Empty, size)), pixels);
        return pixels;
    }
}