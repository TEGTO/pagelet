using System.Drawing;
using BenchmarkDotNet.Attributes;
using Pagelet.Document;
using Pagelet.Tests.Shared;

namespace Pagelet.Perf.Tests.Benchmarks;

[MemoryDiagnoser]
public class PageBenchmarks
{
    private readonly Size _size = new(1224, 1584);
    private TempFolder _folder = null!;
    private string _path = null!;
    private PdfDocument _document = null!;
    private uint[] _pixels = null!;

    [GlobalSetup]
    public void Setup()
    {
        _folder = new TempFolder();
        _path = _folder.Write("text.pdf", TestPdf.ForBenchmark(100));
        _document = PdfDocument.Open(_path);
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
    public string ReadPageText() => _document.PageText(1);
}