using Pagelet.Search;
using Pagelet.Selection;

namespace Pagelet.Tests.Search;

public sealed class TextMatcherTests
{
    [TestCase("The cat, the Cat", "cat", false, 2)]
    [TestCase("The cat, the Cat", "cat", true, 1)]
    [TestCase("The cat, the Cat", "Cat", true, 1)]
    [TestCase("aaaa", "aa", false, 2)]
    [TestCase("one\ntwo", "one two", false, 1)]
    [TestCase("one   two", " one  two ", false, 1)]
    [TestCase("an exam-\nple", "example", false, 1)]
    [TestCase("an exam-\nple", "exam-", false, 1)]
    [TestCase("don\u2019t", "don't", false, 1)]
    [TestCase("\u201Cyes\u201D", "\"yes\"", false, 1)]
    [TestCase("\u65E5\u672C\n\u8A9E", "\u65E5\u672C\u8A9E", false, 1)]
    [TestCase("\u041F\u0420\u0418\u0412\u0406\u0422", "\u043F\u0440\u0438\u0432\u0456\u0442", false, 1)]
    [TestCase("onetwo", "one two", false, 0)]
    [TestCase("text", "   ", false, 0)]
    [TestCase("tex", "text", false, 0)]
    [TestCase("a.c abc", "a.c", false, 1)]
    public void Find_TextAsReadersSeeIt_CountsMatches(string letters, string query, bool matchCase, int expected) =>
        Assert.That(TextMatcher.Find(letters, query, matchCase), Has.Count.EqualTo(expected));

    [Test]
    public void Find_WordSplitOverLines_CoversBothParts() =>
        Assert.That(TextMatcher.Find("an exam-\nple!", "example", matchCase: false), Is.EqualTo([new TextSpan(3, 12)]));
}