using Pagelet.Search;
using Pagelet.Selection;

namespace Pagelet.Tests.Search;

public sealed class SearchResultsTests
{
    private static readonly TextSpan First = new(0, 1);
    private static readonly TextSpan Second = new(5, 6);

    private SearchResults _results = null!;

    [SetUp]
    public void SetUp()
    {
        _results = new SearchResults(new SearchQuery("a", MatchCase: false, FromPage: 4));
        _results.Add(5, [First, Second]);
        _results.Add(9, [First]);
        _results.Add(1, [First]);
    }

    [Test]
    public void Add_PagesInSearchOrder_StartsAtTheFirstOneFoundAndCountsFromTheBeginning()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_results.Current, Is.EqualTo(new SearchMatch(5, First)));
            Assert.That(_results.Summary, Is.EqualTo("2 / 4"));
            Assert.That(_results.On(5), Has.Count.EqualTo(2));
            Assert.That(_results.On(6), Is.Empty);
        }
    }

    [TestCase(1, 5, "3 / 4")]
    [TestCase(2, 9, "4 / 4")]
    [TestCase(3, 1, "1 / 4")]
    [TestCase(-1, 1, "1 / 4")]
    [TestCase(-2, 9, "4 / 4")]
    [TestCase(-3, 5, "3 / 4")]
    public void Step_PastEitherEnd_GoesAround(int steps, int page, string summary)
    {
        for (var i = 0; i < Math.Abs(steps); i++)
        {
            _results.Step(Math.Sign(steps));
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_results.Current!.Value.Page, Is.EqualTo(page));
            Assert.That(_results.Summary, Is.EqualTo(summary));
        }
    }

    [Test]
    public void Summary_NothingFound_SaysSoOnlyWhenComplete()
    {
        var results = new SearchResults(_results.Query);
        results.Step(1);
        var searching = results.Summary;
        results.IsComplete = true;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(searching, Is.Empty);
            Assert.That(results.Summary, Is.EqualTo("None"));
            Assert.That(results.Current, Is.Null);
        }
    }
}