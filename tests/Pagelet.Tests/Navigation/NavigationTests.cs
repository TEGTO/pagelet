using Pagelet.Navigation;
using System.Drawing;

namespace Pagelet.Tests.Navigation;

public sealed class NavigationTests
{
    private static readonly Place Start = new(0, 0);
    private static readonly Place Middle = new(5, 0.5);
    private static readonly Place End = new(9, 0);

    [Test]
    public void History_BackAndForward_ReturnsToWhereEachJumpBegan()
    {
        var history = new History();
        history.Leave(Start);
        history.Leave(Middle);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(history.Back(End), Is.EqualTo(Middle));
            Assert.That(history.Back(Middle), Is.EqualTo(Start));
            Assert.That(history.Back(Start), Is.Null);
            Assert.That(history.Forward(Start), Is.EqualTo(Middle));
            Assert.That(history.Forward(Middle), Is.EqualTo(End));
            Assert.That(history.Forward(End), Is.Null);
        }
    }

    [Test]
    public void History_NewJumpAfterGoingBack_ForgetsTheWayForward()
    {
        var history = new History();
        history.Leave(Start);
        _ = history.Back(End);
        history.Leave(Start);

        Assert.That(history.Forward(Middle), Is.Null);
    }

    [TestCase("https://example.com", true)]
    [TestCase("http://example.com", true)]
    [TestCase("mailto:a@example.com", true)]
    [TestCase("HTTPS://EXAMPLE.COM", true)]
    [TestCase("file:///C:/Windows/notepad.exe", false)]
    [TestCase("ms-settings:privacy", false)]
    [TestCase("javascript:alert(1)", false)]
    [TestCase("C:\\Windows\\notepad.exe", false)]
    [TestCase("notepad.exe", false)]
    [TestCase("", false)]
    [TestCase(null, true)]
    public void IsSafe_Address_AllowsOnlyWebAndMail(string? address, bool expected) =>
        Assert.That(new PageLink(RectangleF.Empty, 0, PointF.Empty, address).IsSafe, Is.EqualTo(expected));
}