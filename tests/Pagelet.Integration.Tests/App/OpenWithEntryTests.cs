using Microsoft.Win32;
using Pagelet.App;

namespace Pagelet.Integration.Tests.App;

public sealed class OpenWithEntryTests
{
    private const string Exe = @"C:\Some folder\Pagelet.exe";

    private string _classes = null!;
    private OpenWithEntry _entry = null!;

    [SetUp]
    public void SetUp()
    {
        _classes = $@"Software\Pagelet.Tests.{Guid.NewGuid():N}";
        _entry = new OpenWithEntry(_classes);
    }

    [TearDown]
    public void TearDown() => Registry.CurrentUser.DeleteSubKeyTree(_classes, throwOnMissingSubKey: false);

    [TestCase("--veloapp-install")]
    [TestCase("--veloapp-updated")]
    public void Handle_InstallOrUpdate_OffersPageletForPdfs(string hook)
    {
        InstallerHooks.Handle([hook, "1.0.0"], _entry, Exe);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Offers(), Is.EqualTo(["Pagelet.pdf"]));
            Assert.That(Registry.GetValue($@"HKEY_CURRENT_USER\{_classes}\Pagelet.pdf\shell\open\command", null, null), Is.EqualTo($"\"{Exe}\" \"%1\""));
        }
    }

    [Test]
    public void Handle_Uninstall_RemovesOnlyItsOwnEntry()
    {
        Registry.SetValue($@"HKEY_CURRENT_USER\{_classes}\.pdf\OpenWithProgids", "Other.pdf", string.Empty);
        InstallerHooks.Handle(["--veloapp-install", "1.0.0"], _entry, Exe);

        InstallerHooks.Handle(["--veloapp-uninstall", "1.0.0"], _entry, Exe);

        using var type = Registry.CurrentUser.OpenSubKey($@"{_classes}\Pagelet.pdf");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Offers(), Is.EqualTo(["Other.pdf"]));
            Assert.That(type, Is.Null);
        }
    }

    [Test]
    public void Unregister_NeverRegistered_DoesNothing() => Assert.That(_entry.Unregister, Throws.Nothing);

    private string[] Offers()
    {
        using var key = Registry.CurrentUser.OpenSubKey($@"{_classes}\.pdf\OpenWithProgids");
        return key!.GetValueNames();
    }
}