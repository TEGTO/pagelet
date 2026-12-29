using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace Pagelet.Tests.Shared;

// Writes small PDFs by hand, so tests control every byte and need no licensed documents.
internal sealed class TestPdf
{
    private const string LastBand = "1 0 1 rg 72 710 468 60 re f";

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

    // One page with a signature field, filled in or still empty.
    public static byte[] WithSignature(bool isSigned)
    {
        var pdf = new TestPdf();
        pdf.Add("<< /Type /Catalog /Pages 2 0 R /AcroForm << /SigFlags 1 /Fields [4 0 R] >> >>");
        pdf.Add("<< /Type /Pages /Count 1 /Kids [5 0 R] >>");
        pdf.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
        pdf.Add($"<< /FT /Sig /T (Signature){(isSigned ? " /V << /Type /Sig /Filter /Adobe.PPKLite /Contents <00> /ByteRange [0 0 0 0] >>" : "")} >>");
        pdf.AddPage("BT /F1 24 Tf 72 700 Td (Signed) Tj ET", "3 0 R");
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

    // A map-like page: 30,000 short coloured curves. The band comes last, so it appears when the page is complete.
    public static byte[] Drawing()
    {
        var random = new Random(1);
        var content = new StringBuilder("0.5 w ");
        for (var i = 0; i < 30_000; i++)
        {
            int x = random.Next(40, 540), y = random.Next(40, 690);
            _ = content.Append(CultureInfo.InvariantCulture, $"0.{random.Next(10)} 0.{random.Next(10)} 0.5 RG {x} {y} m {x + random.Next(30)} {y + 9} {x + 9} {y + random.Next(30)} {x + 30} {y + 20} c S ");
        }

        return Pages(4, content + LastBand);
    }

    // Noisy A4 colour scans at 300 dpi.
    public static byte[] Scan()
    {
        const int Width = 2480, Height = 3508;
        var samples = new byte[Width * Height * 3];
        var random = new Random(1);
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = (byte)(random.Next(8) + (i / (Width * 90) % 3 == 0 ? 40 : 240));
        }

        using var packed = new MemoryStream();
        using (var zip = new ZLibStream(packed, CompressionLevel.Fastest, leaveOpen: true))
        {
            zip.Write(samples);
        }

        var hex = Convert.ToHexString(packed.GetBuffer(), 0, (int)packed.Length);
        return Pages(4, "q 612 0 0 792 0 0 cm /Im1 Do Q " + LastBand,
            $"<< /Type /XObject /Subtype /Image /Width {Width} /Height {Height} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter [/ASCIIHexDecode /FlateDecode] /Length {hex.Length + 1} >>\nstream\n{hex}>\nendstream");
    }

    private static byte[] Pages(int count, string content, string picture = "<< >>")
    {
        var pdf = new TestPdf();
        pdf.Add("<< /Type /Catalog /Pages 2 0 R >>");
        pdf.Add($"<< /Type /Pages /Count {count} /Kids [{string.Join(' ', Enumerable.Range(0, count).Select(i => $"{5 + (i * 2)} 0 R"))}] >>");
        pdf.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
        pdf.Add(picture);
        for (var i = 0; i < count; i++)
        {
            pdf.AddPage(content, "3 0 R");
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

    // The first page draws for seconds; the second at once.
    public static byte[] SlowPage()
    {
        var pdf = new TestPdf();
        pdf.Add("<< /Type /Catalog /Pages 2 0 R >>");
        pdf.Add("<< /Type /Pages /Count 2 /Kids [4 0 R 6 0 R] >>");
        pdf.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
        pdf.AddPage(string.Concat(Enumerable.Repeat("0 0 612 792 re f ", 200_000)), "3 0 R");
        pdf.AddPage("BT /F1 24 Tf 80 700 Td (Quick) Tj ET", "3 0 R");
        return pdf.Build();
    }

    // Page 1: text, a coloured bar and a small red picture. Page 2: a landscape "scan" (one white picture covering the page).
    // Page 3: text. Labels: i, ii, then 1.
    public static byte[] Mixed()
    {
        var pdf = new TestPdf();
        pdf.Add("<< /Type /Catalog /Pages 2 0 R /PageLabels << /Nums [0 << /S /r >> 2 << /S /D >>] >> >>");
        pdf.Add("<< /Type /Pages /Count 3 /Kids [6 0 R 8 0 R 10 0 R] >>");
        pdf.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
        pdf.Add(Picture("FF0000"));
        pdf.Add(Picture("FFFFFF"));
        pdf.AddPage("1 0.85 0.2 rg 72 690 200 40 re f 0 g BT /F1 24 Tf 80 700 Td (Mixed page) Tj ET q 200 0 0 200 72 400 cm /Im1 Do Q", "3 0 R");
        pdf.AddPage("q 792 0 0 612 0 0 cm /Im2 Do Q BT /F1 24 Tf 80 500 Td (Scanned page) Tj ET", "3 0 R", "792 612");
        pdf.AddPage("BT /F1 24 Tf 80 700 Td (Last page) Tj ET", "3 0 R");
        return pdf.Build();
    }

    // Page 1: links to page 3 and to the web, and two that must not open; then a paragraph whose lines wrap, one inside a word.
    // Page 2: the same paragraph again. Page 3: a chapter in the middle of the page.
    public static byte[] Article()
    {
        const string Paragraph = "BT /F1 12 Tf 72 600 Td 14 TL (The quick brown fox jumps over the lazy dog and reads an exam-) Tj T* "
            + "(ple of a paragraph that is wrapped over a few lines to be joined) Tj T* (again.) Tj ET ";
        var pdf = new TestPdf();
        pdf.Add("<< /Type /Catalog /Pages 2 0 R >>");
        pdf.Add("<< /Type /Pages /Count 3 /Kids [5 0 R 7 0 R 9 0 R] >>");
        pdf.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
        pdf.Add(string.Join(' ', "[",
            Link(720, "/Dest [9 0 R /XYZ 0 500 0]"),
            Link(690, "/A << /S /URI /URI (https://example.com/a) >>"),
            Link(660, "/A << /S /URI /URI (file:///C:/Windows/notepad.exe) >>"),
            Link(630, "/A << /S /Launch /F (calc.exe) >>"),
            "]"));
        pdf.AddPage("BT /F1 12 Tf 72 755 Td 0 -30 TD (Chapter two) Tj T* (Website) Tj T* (File) Tj T* (Program) Tj ET " + Paragraph, "3 0 R", annotations: "4 0 R");
        pdf.AddPage(Paragraph, "3 0 R");
        pdf.AddPage("BT /F1 24 Tf 72 480 Td (Chapter two) Tj ET", "3 0 R");
        return pdf.Build();

        static string Link(int bottom, string target) => $"<< /Type /Annot /Subtype /Link /Rect [72 {bottom} 172 {bottom + 20}] /Border [0 0 0] {target} >>";
    }

    // Six pages. Contents: "Part one" (page 1, open) with "Section" (middle of page 2), "Part two" (page 4, closed) with
    // "Hidden" (page 5), and "Website", which leads out of the document.
    public static byte[] Book()
    {
        var pdf = new TestPdf();
        pdf.Add("<< /Type /Catalog /Pages 2 0 R /Outlines 4 0 R >>");
        pdf.Add($"<< /Type /Pages /Count 6 /Kids [{string.Join(' ', Enumerable.Range(0, 6).Select(i => $"{10 + (i * 2)} 0 R"))}] >>");
        pdf.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
        pdf.Add("<< /Type /Outlines /First 5 0 R /Last 9 0 R /Count 4 >>");
        pdf.Add("<< /Title (Part\\none) /Parent 4 0 R /Next 7 0 R /First 6 0 R /Last 6 0 R /Count 1 /Dest [10 0 R /Fit] >>");
        pdf.Add("<< /Title (Section) /Parent 5 0 R /Dest [12 0 R /XYZ 0 392 0] >>");
        pdf.Add("<< /Title (Part two) /Parent 4 0 R /Prev 5 0 R /Next 9 0 R /First 8 0 R /Last 8 0 R /Count -1 /Dest [16 0 R /Fit] >>");
        pdf.Add("<< /Title (Hidden) /Parent 7 0 R /Dest [18 0 R /Fit] >>");
        pdf.Add("<< /Title (Website) /Parent 4 0 R /Prev 7 0 R /A << /S /URI /URI (https://example.com/) >> >>");
        for (var i = 0; i < 6; i++)
        {
            pdf.AddPage($"BT /F1 24 Tf 72 700 Td (Page {i + 1}) Tj ET", "3 0 R");
        }

        return pdf.Build();
    }

    // One page with annotations as other programs write them: a rectangle, a locked one, a circle, a hidden note, and a
    // rectangle written straight into the page's list.
    public static byte[] Annotated()
    {
        var pdf = new TestPdf();
        pdf.Add("<< /Type /Catalog /Pages 2 0 R >>");
        pdf.Add("<< /Type /Pages /Count 1 /Kids [8 0 R] >>");
        pdf.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
        pdf.Add("<< /Type /Annot /Subtype /Square /Rect [100 500 200 600] /C [0 0 1] /F 4 /T (Ann) /Contents (Theirs) >>");
        pdf.Add("<< /Type /Annot /Subtype /Square /Rect [220 500 320 600] /C [0 0 1] /F 132 /Contents (Locked) >>");
        pdf.Add("<< /Type /Annot /Subtype /Circle /Rect [340 500 440 600] /C [0 0 1] /F 4 /Contents (Circle) >>");
        pdf.Add("<< /Type /Annot /Subtype /Text /Rect [460 500 480 520] /F 2 /Contents (Hidden) >>");
        pdf.AddPage("BT /F1 24 Tf 72 700 Td (Annotated) Tj ET", "3 0 R",
            annotations: "[4 0 R 5 0 R 6 0 R 7 0 R << /Type /Annot /Subtype /Square /Rect [100 300 200 400] /C [0 0 1] /Contents (Inline) >>]");
        return pdf.Build();
    }

    private static string Picture(string color) =>
        $"<< /Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /ASCIIHexDecode /Length {color.Length + 1} >>\nstream\n{color}>\nendstream";

    private void AddPage(string content, string font, string size = "612 792", string annotations = "[]")
    {
        _objects.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {size}] /Resources << /Font << /F1 {font} >> /XObject << /Im1 4 0 R /Im2 5 0 R >> >> /Contents {_objects.Count + 2} 0 R /Annots {annotations} >>");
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
            _ = file.Append(CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{_objects[i]}\nendobj\n");
        }

        var table = file.Length;
        _ = file.Append(CultureInfo.InvariantCulture, $"xref\n0 {_objects.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
        {
            _ = file.Append(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
        }

        _ = file.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {_objects.Count + 1} /Root 1 0 R >>\nstartxref\n{table}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(file.ToString());
    }
}