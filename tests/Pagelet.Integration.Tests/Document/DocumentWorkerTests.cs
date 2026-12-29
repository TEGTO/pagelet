using System.Diagnostics;
using System.Drawing;
using Pagelet.Document;
using Pagelet.Tests.Shared;
using Pagelet.Viewer;

namespace Pagelet.Integration.Tests.Document;

public sealed class DocumentWorkerTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
    private static readonly TileKey FirstPage = new(0, 1, 0, Dark: false, 0, 0);

    private TempFolder _folder = null!;
    private SemaphoreSlim _ready = null!;

    [SetUp]
    public void SetUp()
    {
        _folder = new TempFolder();
        _ready = new SemaphoreSlim(0);
    }

    [TearDown]
    public void TearDown()
    {
        _ready.Dispose();
        _folder.Dispose();
    }

    [Test]
    public void Open_MixedDocument_ReportsRealSizesAndLabels()
    {
        using var worker = Open(TestPdf.Mixed());

        var events = CollectUntil<LabelsRead>(worker);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(events.OfType<PagesMeasured>().Last().Sizes, Is.EqualTo([new SizeF(612, 792), new SizeF(792, 612), new SizeF(612, 792)]));
            Assert.That(events.OfType<LabelsRead>().Single().Labels, Is.EqualTo(["i", "ii", "1"]));
        }
    }

    [Test]
    public void Open_BrokenFile_ReportsTheReason()
    {
        using var worker = Open([1, 2, 3]);

        Assert.That(CollectUntil<OpenFailed>(worker).OfType<OpenFailed>().Single().Reason, Is.Not.Empty);
    }

    [Test]
    public void Want_Tile_DeliversItRendered()
    {
        using var worker = Open(TestPdf.WithPages(1));
        worker.Want([Request(FirstPage)]);

        using var image = CollectUntil<TileRendered>(worker).OfType<TileRendered>().Single().Image;

        Assert.That(image.Pixels().ToArray(), Has.Some.Not.EqualTo(Palette.LightPaper));
    }

    [Test]
    public void Want_PageThatDoesNotExist_ReportsFailureAndKeepsWorking()
    {
        using var worker = Open(TestPdf.WithPages(1));
        worker.Want([Request(FirstPage with { Page = 7 }), Request(FirstPage)]);

        var events = CollectUntil<TileRendered>(worker);
        events.OfType<TileRendered>().Single().Image.Dispose();

        Assert.That(events.OfType<TileFailed>().Single().Key.Page, Is.EqualTo(7));
    }

    [Test]
    public void Want_NewWishesWhileRendering_InterruptsTheOldRender()
    {
        using var worker = Open(TestPdf.SlowPage());
        CollectUntil<PagesMeasured>(worker);
        worker.Want([Request(FirstPage)]);
        Assert.That(SpinWait.SpinUntil(() => worker.IsRendering, Timeout), Is.True);

        var clock = Stopwatch.StartNew();
        worker.Want([Request(FirstPage with { Page = 1 })]);
        using var image = CollectUntil<TileRendered>(worker).OfType<TileRendered>().Single().Image;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(image.Key.Page, Is.EqualTo(1));
            Assert.That(clock.Elapsed, Is.LessThan(TimeSpan.FromSeconds(1)));
        }
    }

    [Test]
    public void Dispose_WhileRendering_DoesNotWaitForTheRender()
    {
        var worker = Open(TestPdf.SlowPage());
        CollectUntil<PagesMeasured>(worker);
        worker.Want([Request(FirstPage)]);
        Assert.That(SpinWait.SpinUntil(() => worker.IsRendering, Timeout), Is.True);

        var clock = Stopwatch.StartNew();
        worker.Dispose();

        Assert.That(clock.Elapsed, Is.LessThan(TimeSpan.FromSeconds(1)));
    }

    private DocumentWorker Open(byte[] pdf) => new(_folder.Write("a.pdf", pdf));

    private static TileRequest Request(TileKey key) => new(key, new Rectangle(0, 0, 612, 792));

    private List<DocumentEvent> CollectUntil<T>(DocumentWorker worker)
        where T : DocumentEvent
    {
        worker.NotifyWith(() => _ready.Release());
        var events = new List<DocumentEvent>();
        while (!events.OfType<T>().Any())
        {
            Assert.That(_ready.Wait(Timeout), Is.True);
            events.AddRange(worker.Collect());
        }

        return events;
    }
}