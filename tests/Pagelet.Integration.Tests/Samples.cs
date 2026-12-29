using Pagelet.Annotations;
using Pagelet.Document;
using Pagelet.Saving;
using Pagelet.Tests.Shared;
using System.Drawing;

namespace Pagelet.Integration.Tests;

[Explicit("Writes PDFs to artifacts/samples for tools/compare-readers.ps1 and for checking saved files in other readers.")]
public sealed class Samples
{
    [Test]
    public void Write()
    {
        var root = TestContext.CurrentContext.TestDirectory;
        while (!File.Exists(Path.Combine(root, "Pagelet.slnx")))
        {
            root = Path.GetDirectoryName(root)!;
        }

        var folder = Directory.CreateDirectory(Path.Combine(root, "artifacts", "samples")).FullName;
        File.WriteAllBytes(Path.Combine(folder, "text-100.pdf"), TestPdf.ForBenchmark(100));
        File.WriteAllBytes(Path.Combine(folder, "text-3000.pdf"), TestPdf.ForBenchmark(3000));
        File.WriteAllBytes(Path.Combine(folder, "japanese.pdf"), TestPdf.WithFontNotEmbedded());

        File.WriteAllBytes(Path.Combine(folder, "mixed.pdf"), TestPdf.Mixed());
        File.WriteAllBytes(Path.Combine(folder, "article.pdf"), TestPdf.Article());
        File.WriteAllBytes(Path.Combine(folder, "book.pdf"), TestPdf.Book());

        File.WriteAllBytes(Path.Combine(folder, "drawing.pdf"), TestPdf.Drawing());
        File.WriteAllBytes(Path.Combine(folder, "scan.pdf"), TestPdf.Scan());

        var plain = Path.Combine(folder, "saved.pdf");
        File.WriteAllBytes(plain, TestPdf.WithPages(2, withContents: true));
        Annotate(plain);

        var encrypted = Path.Combine(folder, "saved-encrypted.pdf");
        File.Copy(Path.Combine(TestContext.CurrentContext.TestDirectory, "Pdfs", "aes256-no-password.pdf"), encrypted, overwrite: true);
        Annotate(encrypted);

        var signed = Path.Combine(folder, "signed.pdf");
        File.WriteAllBytes(signed, TestPdf.WithSignature(isSigned: true));

        Assert.That(Directory.GetFiles(folder, "*.pdf"), Has.Length.EqualTo(11));
    }

    private static void Annotate(string path)
    {
        using var document = PdfDocument.Open(path);
        document.Edit(0, 1, () =>
        {
            document.Add(new NewAnnotation(AnnotationKind.Note, 0, [new PointF(420, 60)], ToolStyles.Yellow, Text: "Note from Pagelet, Нотатка"));
            document.Add(new NewAnnotation(AnnotationKind.TextBox, 0, [new PointF(72, 200), new PointF(372, 240)], ToolStyles.Red, Text: "Text box from Pagelet, Текст"));
            document.Add(new NewAnnotation(AnnotationKind.Arrow, 0, [new PointF(100, 400), new PointF(300, 300)], ToolStyles.Red, 2));
            document.Add(new NewAnnotation(AnnotationKind.Highlight, 0, [new PointF(70, 70), new PointF(170, 100)], ToolStyles.Yellow));
            document.AddBookmark("First page", 0, 0);
            document.AddBookmark("Second page", 1, 100);
        });
        PdfSaver.Save(document);
    }
}