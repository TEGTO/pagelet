using System.Drawing;
using Pagelet.Document;
using Pagelet.Tests.Shared;
using Pagelet.Viewer;

namespace Pagelet.Integration.Tests.Viewer;

public sealed class PageFrameTests
{
    private const uint White = 0xFFFFFFFF;

    [Test]
    public void Draw_PageTallerThanFrame_FillsTheWidthBetweenMarginsDownToTheBottom()
    {
        using var folder = new TempFolder();
        using var document = PdfDocument.Open(folder.Write("a.pdf", TestPdf.WithPages(1)));
        var size = new Size(484, 300);
        var frame = new uint[size.Width * size.Height];

        PageFrame.Draw(document, page: 0, frame, size);

        var lastRow = frame.AsSpan(size.Width * (size.Height - 1), size.Width);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(frame.AsSpan(0, size.Width * PageFit.Margin).ContainsAnyExcept(PageFrame.Background), Is.False);
            Assert.That(lastRow.IndexOf(White), Is.EqualTo(PageFit.Margin));
            Assert.That(lastRow.LastIndexOf(White), Is.EqualTo(size.Width - PageFit.Margin - 1));
            Assert.That(lastRow[..PageFit.Margin].ContainsAnyExcept(PageFrame.Background), Is.False);
            Assert.That(lastRow[^PageFit.Margin..].ContainsAnyExcept(PageFrame.Background), Is.False);
        }
    }

    [Test]
    public void Draw_FrameSmallerThanMargin_ShowsOnlyBackground()
    {
        using var folder = new TempFolder();
        using var document = PdfDocument.Open(folder.Write("a.pdf", TestPdf.WithPages(1)));
        var frame = new uint[100];

        PageFrame.Draw(document, page: 0, frame, new Size(10, 10));

        Assert.That(frame, Is.All.EqualTo(PageFrame.Background));
    }
}