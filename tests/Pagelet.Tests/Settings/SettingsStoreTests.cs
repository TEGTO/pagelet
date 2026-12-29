using Pagelet.Settings;
using Pagelet.Tests.Shared;

namespace Pagelet.Tests.Settings;

public sealed class SettingsStoreTests
{
    private TempFolder _folder = null!;
    private string _path = null!;

    [SetUp]
    public void SetUp()
    {
        _folder = new TempFolder();
        _path = Path.Combine(_folder.Path, "nested", "settings.json");
    }

    [TearDown]
    public void TearDown() => _folder.Dispose();

    [Test]
    public void Save_ChangedSettings_LoadReturnsThem()
    {
        var settings = new AppSettings { Theme = Theme.Dark, DarkPages = true, ShowSidebar = true, SidebarPanel = SidebarPanel.Thumbnails, SidebarWidth = 300.5f };

        SettingsStore.Save(_path, settings);

        Assert.That(SettingsStore.Load(_path), Is.EqualTo((settings, (string?)null)));
    }

    [Test]
    public void Load_NoFile_ReturnsDefaultsSilently() =>
        Assert.That(SettingsStore.Load(_path), Is.EqualTo((new AppSettings(), (string?)null)));

    [Test]
    public void Load_CorruptFile_ReturnsDefaultsWithAWarning()
    {
        var (settings, warning) = SettingsStore.Load(_folder.Write("bad.json", "{ not json"u8.ToArray()));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(settings, Is.EqualTo(new AppSettings()));
            Assert.That(warning, Is.Not.Null);
        }
    }

    [TestCase("[]")]
    [TestCase("""{ "Theme": "Pink", "DarkPages": 3, "Newer": 1 }""")]
    [TestCase("""{ "Theme": "7" }""")]
    public void Deserialize_WrongOrUnknownValues_KeepsDefaults(string text) =>
        Assert.That(SettingsStore.Deserialize(text), Is.EqualTo(new AppSettings()));
}