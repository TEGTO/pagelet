using Pagelet.Document;
using Pagelet.Navigation;
using Pagelet.Saving;
using Pagelet.Search;
using Pagelet.Tests.Shared;
using Pagelet.Viewer;
using System.Diagnostics;
using System.Drawing;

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
        _ = CollectUntil<PagesMeasured>(worker);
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
    public void Want_InterruptedTileWantedAgain_StillDeliversIt()
    {
        using var worker = Open(TestPdf.Drawing());
        _ = CollectUntil<PagesMeasured>(worker);
        worker.Want([Request(FirstPage)]);
        Assert.That(SpinWait.SpinUntil(() => worker.IsRendering, Timeout), Is.True);

        worker.Want([]);
        worker.Want([Request(FirstPage)]);
        using var image = CollectUntil<TileRendered>(worker).OfType<TileRendered>().Single().Image;

        Assert.That(image.Key, Is.EqualTo(FirstPage));
    }

    [Test]
    public void Want_Page_DeliversItsTextAndLinks()
    {
        using var worker = Open(TestPdf.Article());
        worker.Want([new PageRequest(0)]);

        var page = CollectUntil<PageRead>(worker).OfType<PageRead>().Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(page.Text.Letters, Does.StartWith("Chapter two"));
            Assert.That(page.Links, Has.Length.EqualTo(4));
        }
    }

    [Test]
    public void Want_TextOfAPageThatDoesNotExist_IsEmpty()
    {
        using var worker = Open(TestPdf.WithPages(1));
        worker.Want([new PageRequest(7)]);

        Assert.That(CollectUntil<PageRead>(worker).OfType<PageRead>().Single().Text.Letters, Is.Empty);
    }

    [Test]
    public void Search_FromTheMiddle_GoesAroundTheDocument()
    {
        using var worker = Open(TestPdf.WithPages(4, "needle"));
        _ = CollectUntil<PagesMeasured>(worker);
        var query = new SearchQuery("needle", MatchCase: false, FromPage: 2);

        worker.Search(query);
        var events = CollectUntil<SearchEnded>(worker);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(events.OfType<PageSearched>().Select(e => e.Page), Is.EqualTo([2, 3, 0, 1]));
            Assert.That(events.OfType<PageSearched>().Select(e => e.Query), Is.All.SameAs(query));
        }
    }

    [Test]
    public void Search_NewText_StopsTheOldSearch()
    {
        using var worker = Open(TestPdf.ForBenchmark(1000));
        _ = CollectUntil<PagesMeasured>(worker);
        var old = new SearchQuery("fox", MatchCase: false, FromPage: 0);

        worker.Search(old);
        worker.Search(new SearchQuery("dog", MatchCase: false, FromPage: 0));
        var events = CollectUntil<SearchEnded>(worker);

        Assert.That(events.OfType<SearchEnded>().Select(e => e.Query), Has.None.SameAs(old));
    }

    [Test]
    public void Search_PageThatTakesSeconds_DoesNotDelayATile()
    {
        using var worker = Open(TestPdf.SlowPage());
        _ = CollectUntil<PagesMeasured>(worker);
        worker.Search(new SearchQuery("quick", MatchCase: false, FromPage: 0));

        var clock = Stopwatch.StartNew();
        worker.Want([Request(FirstPage with { Page = 1 })]);
        CollectUntil<TileRendered>(worker).OfType<TileRendered>().Single().Image.Dispose();

        Assert.That(clock.Elapsed, Is.LessThan(TimeSpan.FromSeconds(1)));
    }

    [Test]
    public void Search_Interrupted_StillFindsEverything()
    {
        using var worker = Open(TestPdf.ForBenchmark(300));
        _ = CollectUntil<PagesMeasured>(worker);
        worker.Search(new SearchQuery("line 44:", MatchCase: false, FromPage: 0));

        var events = new List<DocumentEvent>();
        for (var i = 0; i < 50; i++)
        {
            worker.Want([Request(FirstPage with { Page = i })]);
            _ = SpinWait.SpinUntil(() => false, 1);
            events.AddRange(worker.Collect());
        }

        if (!events.OfType<SearchEnded>().Any())
        {
            events.AddRange(CollectUntil<SearchEnded>(worker));
        }

        foreach (var tile in events.OfType<TileRendered>())
        {
            tile.Image.Dispose();
        }

        Assert.That(events.OfType<PageSearched>().Select(e => e.Page), Is.EqualTo(Enumerable.Range(0, 300)));
    }

    [Test]
    public void Dispose_WhileRendering_DoesNotWaitForTheRender()
    {
        var worker = Open(TestPdf.SlowPage());
        _ = CollectUntil<PagesMeasured>(worker);
        worker.Want([Request(FirstPage)]);
        Assert.That(SpinWait.SpinUntil(() => worker.IsRendering, Timeout), Is.True);

        var clock = Stopwatch.StartNew();
        worker.Dispose();

        Assert.That(clock.Elapsed, Is.LessThan(TimeSpan.FromSeconds(1)));
    }

    [Test]
    public void ReadContents_Book_DeliversEveryLevelWithItsTarget()
    {
        using var worker = Open(TestPdf.Book());

        worker.ReadContents();
        var entries = CollectUntil<ContentsRead>(worker).OfType<ContentsRead>().Single().Entries;

        Assert.That(entries, Is.EqualTo([
            new ContentsEntry(0, "Part one", 0, PointF.Empty, IsOpen: true),
            new ContentsEntry(1, "Section", 1, new PointF(0, 400), IsOpen: false),
            new ContentsEntry(0, "Part two", 3, PointF.Empty, IsOpen: false),
            new ContentsEntry(1, "Hidden", 4, PointF.Empty, IsOpen: false),
            new ContentsEntry(0, "Website", -1, PointF.Empty, IsOpen: false),
        ]));
    }

    [Test]
    public void FreePictures_ThenWantATile_StillRendersIt()
    {
        using var worker = Open(TestPdf.Mixed());
        worker.Want([Request(FirstPage)]);
        CollectUntil<TileRendered>(worker).OfType<TileRendered>().Single().Image.Dispose();

        worker.FreePictures();
        worker.ReadContents();
        _ = CollectUntil<ContentsRead>(worker);
        worker.Want([Request(FirstPage)]);
        using var image = CollectUntil<TileRendered>(worker).OfType<TileRendered>().Single().Image;

        Assert.That(image.Pixels().ToArray(), Has.Some.EqualTo(0xFFFF0000));
    }

    [TestCase(null, true)]
    [TestCase("wrong", true)]
    [TestCase("secret", false)]
    public void Open_ProtectedFile_NeedsTheRightPassword(string? password, bool needed)
    {
        using var worker = new DocumentWorker(Path.Combine(TestContext.CurrentContext.TestDirectory, "Pdfs", "aes256.pdf"), new ChangeStore(_folder.Path), password);

        var first = CollectUntil<DocumentEvent>(worker)[0];

        Assert.That(first is OpenFailed { PasswordNeeded: true }, Is.EqualTo(needed));
    }

    [Test]
    public void FileReplaced_ByAnotherProgram_IsReported()
    {
        using var worker = Open(TestPdf.WithPages(1));
        _ = CollectUntil<PagesMeasured>(worker);

        File.Replace(_folder.Write("new.pdf", TestPdf.WithPages(2)), Path.Combine(_folder.Path, "a.pdf"), null);

        Assert.That(CollectUntil<FileChanged>(worker).OfType<FileChanged>().Count(), Is.EqualTo(1));
    }

    private DocumentWorker Open(byte[] pdf) => new(_folder.Write("a.pdf", pdf), new ChangeStore(_folder.Path));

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