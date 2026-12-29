using Pagelet.Viewer;
using System.Drawing;

namespace Pagelet.Tests.Viewer;

public sealed class TileTests
{
    private static readonly TileKey Page = new(0, 1, 0, Dark: false, 0, 0);
    private static readonly RectangleF Everything = new(0, 0, 1000, 1000);

    [Test]
    public void Covering_NormalPage_IsOneTile()
    {
        var size = new Size(1000, 1300);

        Assert.That(TileGrid.Covering(Page, size, new Rectangle(0, 900, 1000, 800)), Is.EqualTo([new TileRequest(Page, new Rectangle(Point.Empty, size))]));
    }

    [Test]
    public void Covering_HugePage_ReturnsOnlyTilesOnScreen()
    {
        var tiles = TileGrid.Covering(Page, new Size(6000, 8000), new Rectangle(1400, 100, 1000, 800)).ToList();

        Assert.That(tiles.Select(t => t.Key.Column), Is.EqualTo([0, 1]));
    }

    [Test]
    public void Covering_WholeHugePage_LeavesNoGapsOrOverlaps()
    {
        var size = new Size(4001, 3001);

        var tiles = TileGrid.Covering(Page, size, new Rectangle(Point.Empty, size)).ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(tiles.Sum(t => t.Bounds.Width * t.Bounds.Height), Is.EqualTo(size.Width * size.Height));
            Assert.That(tiles.Select(t => Math.Max(t.Bounds.Width, t.Bounds.Height)), Is.All.LessThanOrEqualTo(TileGrid.MaxSide));
        }
    }

    [Test]
    public void Covering_PageOffScreen_ReturnsNothing() =>
        Assert.That(TileGrid.Covering(Page, new Size(100, 100), new Rectangle(0, 200, 100, 100)), Is.Empty);

    [Test]
    public void Trim_OverTheLimit_DropsTheLeastRecentlyShown()
    {
        using var cache = new TileCache(limit: 2 * 400);
        foreach (var page in Enumerable.Range(0, 3))
        {
            cache.BeginFrame();
            cache.Add(Tile(page));
        }

        cache.BeginFrame();
        _ = cache.Find(Page);
        cache.Trim();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(cache.Find(Page), Is.Not.Null);
            Assert.That(cache.Find(Page with { Page = 1 }), Is.Null);
            Assert.That(cache.Find(Page with { Page = 2 }), Is.Not.Null);
            Assert.That(cache.Bytes, Is.EqualTo(800));
        }
    }

    [Test]
    public void Trim_EverythingOnScreen_KeepsItEvenOverTheLimit()
    {
        using var cache = new TileCache(limit: 100);
        cache.BeginFrame();
        cache.Add(Tile(0));
        cache.Add(Tile(1));

        cache.Trim();

        Assert.That(cache.Count, Is.EqualTo(2));
    }

    [Test]
    public void DropUnused_AfterAFrame_KeepsWhatItShowedAndOtherDocuments()
    {
        using var cache = new TileCache(limit: 10_000);
        var other = new TileImage(new TileRequest(Page with { Document = 7 }, new Rectangle(0, 0, 10, 10)));
        cache.Add(Tile(0));
        cache.Add(Tile(1));
        cache.Add(other);
        cache.BeginFrame();
        _ = cache.Find(Page);

        cache.DropUnused(k => k.Document == Page.Document);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(cache.Count, Is.EqualTo(2));
            Assert.That(cache.Find(Page with { Page = 1 }), Is.Null);
            Assert.That(cache.Find(other.Key), Is.SameAs(other));
        }
    }

    [Test]
    public void StandIns_SamePageAtAnotherZoom_AreFoundUntilDropped()
    {
        using var cache = new TileCache(limit: 10_000);
        cache.Add(Tile(0));
        cache.Add(Tile(1));
        var zoomed = Page with { Scale = 2 };

        var found = cache.StandIns(zoomed, Everything);
        cache.DropStandIns(zoomed);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(found, Has.Count.EqualTo(1));
            Assert.That(cache.StandIns(zoomed, Everything), Is.Empty);
            Assert.That(cache.Count, Is.EqualTo(1));
        }
    }

    [Test]
    public void StandIns_SeveralZooms_UsesTheOneCoveringMostOfTheView()
    {
        using var cache = new TileCache(limit: 10_000);
        cache.Add(new TileImage(new TileRequest(Page with { Scale = 4 }, new Rectangle(0, 0, 10, 10))));
        cache.Add(new TileImage(new TileRequest(Page with { Scale = 0.5f }, new Rectangle(0, 0, 10, 10))));

        Assert.That(cache.StandIns(Page, Everything).Select(i => i.Key.Scale), Is.EqualTo([0.5f]));
    }

    [Test]
    public void StandIns_PageAsItWasBeforeAChange_IsFoundUntilDropped()
    {
        using var cache = new TileCache(limit: 10_000);
        cache.Add(Tile(0));
        cache.Add(Tile(0, Page with { Edition = 1 }));

        var found = cache.StandIns(Page with { Edition = 1 }, Everything);
        cache.DropStandIns(Page with { Edition = 1 });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(found.Select(i => i.Key.Edition), Is.EqualTo([0]));
            Assert.That(cache.Count, Is.EqualTo(1));
        }
    }

    [Test]
    public void StandIns_OtherRotationOrDarkness_AreNotUsed()
    {
        using var cache = new TileCache(limit: 10_000);
        cache.Add(Tile(0));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(cache.StandIns(Page with { Scale = 2, Rotation = 90 }, Everything), Is.Empty);
            Assert.That(cache.StandIns(Page with { Scale = 2, Dark = true }, Everything), Is.Empty);
        }
    }

    [Test]
    public void DropStandIns_ThumbnailOrOtherDocument_Stay()
    {
        using var cache = new TileCache(limit: 10_000);
        cache.Add(Tile(0, Page with { IsThumbnail = true, Scale = 0.2f }));
        cache.Add(Tile(0, Page with { Document = 2, Scale = 2 }));
        cache.Add(Tile(0, Page with { Scale = 3 }));

        cache.DropStandIns(Page);

        Assert.That(cache.Count, Is.EqualTo(2));
    }

    [Test]
    public void Forget_Document_ReturnsOnlyItsMemory()
    {
        using var cache = new TileCache(limit: 10_000);
        cache.Add(Tile(0, Page with { Document = 1 }));
        cache.Add(Tile(0, Page with { Document = 2 }));

        cache.Forget(1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(cache.Find(Page with { Document = 2 }), Is.Not.Null);
            Assert.That(cache.Bytes, Is.EqualTo(400));
        }
    }

    [Test]
    public void Pixels_AfterDispose_Throws()
    {
        var image = Tile(0);
        image.Dispose();

        Assert.That(() => image.Pixels().Length, Throws.TypeOf<ObjectDisposedException>());
    }

    private static TileImage Tile(int page, TileKey? key = null) => new(new TileRequest(key ?? Page with { Page = page }, new Rectangle(0, 0, 10, 10)));
}