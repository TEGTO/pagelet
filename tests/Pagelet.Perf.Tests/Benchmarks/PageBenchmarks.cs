using BenchmarkDotNet.Attributes;
using Pagelet.Document;
using Pagelet.Search;
using Pagelet.Tests.Shared;
using System.Drawing;

namespace Pagelet.Perf.Tests.Benchmarks;

[MemoryDiagnoser]
public class PageBenchmarks
{
    private readonly Size _size = new(1224, 1584);
    private TempFolder _folder = null!;
    private string _path = null!;
    private PdfDocument _document = null!;
    private uint[] _pixels = null!;
    private string _letters = null!;

    [GlobalSetup]
    public void Setup()
    {
        _folder = new TempFolder();
        _path = _folder.Write("text.pdf", TestPdf.ForBenchmark(100));
        _document = PdfDocument.Open(_path);
        _letters = _document.ReadPageText(1)!.Letters;
        _pixels = new uint[_size.Width * _size.Height];
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _document.Dispose();
        _folder.Dispose();
    }

    [Benchmark]
    public void Open() => PdfDocument.Open(_path).Dispose();

    [Benchmark]
    public void RenderPageAt200Percent() => _document.Render(new PageView(1, 2, 0, Dark: false, new Rectangle(Point.Empty, _size)), _pixels);

    [Benchmark]
    public void RenderDarkPageAt200Percent() => _document.Render(new PageView(1, 2, 0, Dark: true, new Rectangle(Point.Empty, _size)), _pixels);

    [Benchmark]
    public int SearchPage() => TextMatcher.Find(_letters, "long report", matchCase: false).Count;

    [Benchmark]
    public object? ReadPageText() => _document.ReadPageText(1);
}