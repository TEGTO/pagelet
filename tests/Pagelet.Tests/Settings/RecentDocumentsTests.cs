using Pagelet.Navigation;
using Pagelet.Settings;
using Pagelet.Tests.Shared;
using Pagelet.Viewer;
using System.Globalization;

namespace Pagelet.Tests.Settings;

public sealed class RecentDocumentsTests
{
    private static readonly DocumentState State = new(new Place(7, 0.25), 0.4, Zoom.Custom(1.5f), 90);

    [Test]
    public void Save_ThenLoad_FindsTheStateWhateverTheCaseOfThePath()
    {
        using var folder = new TempFolder();
        var file = Path.Combine(folder.Path, "documents.json");
        var recent = new RecentDocuments();
        recent.Remember(@"C:\Books\Звіт.pdf", State);

        recent.Save(file);
        var (loaded, warning) = RecentDocuments.Load(file);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(loaded.Find(@"c:\books\звіт.PDF"), Is.EqualTo(State));
            Assert.That(loaded.Find(@"C:\other.pdf"), Is.Null);
            Assert.That(warning, Is.Null);
        }
    }

    [Test]
    public void Remember_MoreThanTheLimit_ForgetsTheOldest()
    {
        var recent = new RecentDocuments();
        for (var i = 0; i <= RecentDocuments.MaxCount; i++)
        {
            recent.Remember(i.ToString(CultureInfo.InvariantCulture), State);
        }

        recent.Remember("5", State);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(recent.Count, Is.EqualTo(RecentDocuments.MaxCount));
            Assert.That(recent.Find("0"), Is.Null);
            Assert.That(recent.Find("1"), Is.Not.Null);
        }
    }

    [Test]
    public void Deserialize_NonsenseValues_AreMadeUsable()
    {
        var recent = RecentDocuments.Deserialize("""[3, { "Page": 1 }, { "Path": "a", "Page": -4, "Offset": "x", "Mode": "Custom", "Factor": 900, "Rotation": -100 }]""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(recent.Count, Is.EqualTo(1));
            Assert.That(recent.Find("a"), Is.EqualTo(new DocumentState(default, 0.5, Zoom.Custom(Zoom.Max), 270)));
        }
    }

    [Test]
    public void Deserialize_NotAList_IsEmpty() => Assert.That(RecentDocuments.Deserialize("{}").Count, Is.Zero);
}