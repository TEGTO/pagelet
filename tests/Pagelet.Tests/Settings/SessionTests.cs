using Pagelet.Settings;

namespace Pagelet.Tests.Settings;

public sealed class SessionTests
{
    [Test]
    public void Serialize_ThenDeserialize_KeepsTabsAndTheActiveOne()
    {
        var loaded = Session.Deserialize(new Session([@"C:\a.pdf", @"C:\Звіт.pdf"], 1).Serialize());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(loaded.Paths, Is.EqualTo([@"C:\a.pdf", @"C:\Звіт.pdf"]));
            Assert.That(loaded.ActivePath, Is.EqualTo(@"C:\Звіт.pdf"));
        }
    }

    [TestCase("[]", null)]
    [TestCase("""{ "Paths": 3 }""", null)]
    [TestCase("""{ "Paths": [] }""", null)]
    [TestCase("""{ "Active": 9, "Paths": ["a", 1, "", "b"] }""", "b")]
    [TestCase("""{ "Active": -1, "Paths": ["a", "b"] }""", "a")]
    public void Deserialize_WrongValues_KeepsWhatIsUsable(string text, string? active) =>
        Assert.That(Session.Deserialize(text).ActivePath, Is.EqualTo(active));
}