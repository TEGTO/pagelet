using System.Globalization;
using System.Text;

namespace Pagelet.Tests.Shared;

// Writes small PDFs by hand, so tests control every byte and need no licensed documents.
internal sealed class TestPdf
{
    private readonly List<string> _objects = [];

    private TestPdf()
    {
    }

    // Pages are 612 x 792 points and each says "Page N" plus the extra line.
    public static byte[] WithPages(int count, string text = "", bool withContents = false)
    {
        var pdf = new TestPdf();
        var first = 4 + (withContents ? 2 : 0);
        var kids = string.Join(' ', Enumerable.Range(0, count).Select(i => $"{first + (i * 2)} 0 R"));
        pdf.Add($"<< /Type /Catalog /Pages 2 0 R{(withContents ? " /Outlines 4 0 R" : "")} >>");
        pdf.Add($"<< /Type /Pages /Count {count} /Kids [{kids}] >>");
        pdf.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
        if (withContents)
        {
            pdf.Add("<< /Type /Outlines /First 5 0 R /Last 5 0 R /Count 1 >>");
            pdf.Add($"<< /Title (Chapter 1) /Parent 4 0 R /Dest [{first} 0 R /Fit] >>");
        }

        for (var i = 0; i < count; i++)
        {
            pdf.AddPage($"BT /F1 24 Tf 72 700 Td (Page {i + 1}) Tj 0 -40 Td ({text}) Tj ET", "3 0 R");
        }

        return pdf.Build();
    }

    // A page of text per page, with a magenta band at the top of the first one: the comparison script waits for that colour.
    public static byte[] ForBenchmark(int count)
    {
        var lines = string.Concat(Enumerable.Range(1, 44).Select(i => $"(Line {i}: the quick brown fox jumps over the lazy dog, then reads a long report about it.) Tj 0 -14 Td "));
        var pdf = new TestPdf();
        pdf.Add("<< /Type /Catalog /Pages 2 0 R >>");
        pdf.Add($"<< /Type /Pages /Count {count} /Kids [{string.Join(' ', Enumerable.Range(0, count).Select(i => $"{4 + (i * 2)} 0 R"))}] >>");
        pdf.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
        for (var i = 0; i < count; i++)
        {
            pdf.AddPage($"{(i == 0 ? "1 0 1 rg 72 710 468 60 re f 0 g " : "")}BT /F1 12 Tf 72 690 Td (Page {i + 1}) Tj 0 -14 Td {lines}ET", "3 0 R");
        }

        return pdf.Build();
    }

    // Japanese text ("日本語") in a font the file only names, as many older documents do.
    public static byte[] WithFontNotEmbedded()
    {
        var pdf = new TestPdf();
        pdf.Add("<< /Type /Catalog /Pages 2 0 R >>");
        pdf.Add("<< /Type /Pages /Count 1 /Kids [6 0 R] >>");
        pdf.Add("<< /Type /Font /Subtype /Type0 /BaseFont /MS-Mincho /Encoding /UniJIS-UTF16-H /DescendantFonts [4 0 R] >>");
        pdf.Add("<< /Type /Font /Subtype /CIDFontType0 /BaseFont /MS-Mincho /CIDSystemInfo << /Registry (Adobe) /Ordering (Japan1) /Supplement 6 >> /FontDescriptor 5 0 R >>");
        pdf.Add("<< /Type /FontDescriptor /FontName /MS-Mincho /Flags 4 /FontBBox [0 -137 1000 859] /ItalicAngle 0 /Ascent 859 /Descent -137 /CapHeight 709 /StemV 80 >>");
        pdf.AddPage("BT /F1 96 Tf 72 600 Td <65E5672C8A9E> Tj ET", "3 0 R");
        return pdf.Build();
    }

    private void AddPage(string content, string font)
    {
        _objects.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 {font} >> >> /Contents {_objects.Count + 2} 0 R >>");
        _objects.Add($"<< /Length {content.Length} >>\nstream\n{content}\nendstream");
    }

    private void Add(string body) => _objects.Add(body);

    private byte[] Build()
    {
        var file = new StringBuilder("%PDF-1.7\n");
        var offsets = new List<int>();
        for (var i = 0; i < _objects.Count; i++)
        {
            offsets.Add(file.Length);
            file.Append(CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{_objects[i]}\nendobj\n");
        }

        var table = file.Length;
        file.Append(CultureInfo.InvariantCulture, $"xref\n0 {_objects.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
        {
            file.Append(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
        }

        file.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {_objects.Count + 1} /Root 1 0 R >>\nstartxref\n{table}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(file.ToString());
    }
}