using Pagelet.Annotations;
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
        var settings = new AppSettings { Theme = Theme.Dark, DarkPages = true, ThemeBefore = Theme.Light, ShowSidebar = true, SidebarPanel = SidebarPanel.Thumbnails, SidebarWidth = 300.5f, Window = new WindowPlace(-1200, 40, 900, 700, IsMaximized: true) };

        SettingsStore.Save(_path, settings);

        Assert.That(SettingsStore.Load(_path), Is.EqualTo((settings, (string?)null)));
    }

    [Test]
    public void Save_ChangedTool_LoadReturnsItAndLeavesTheOthers()
    {
        var pen = new ToolStyle(0xFF123456, 4);

        SettingsStore.Save(_path, new AppSettings { ShowAnnotateBar = true, WriteIntoPdf = false, DefaultZoom = DefaultZoom.FitWidth, SmoothScrolling = false, ViewMode = ViewMode.Overview, IsContinuous = false, ShowScrollBars = false, ShowToolbar = false, RememberTabs = false, Author = "Ann", Tools = ToolStyles.Default.With(AnnotationKind.Pen, pen) });

        var loaded = SettingsStore.Load(_path).Settings;
        using (Assert.EnterMultipleScope())
        {
            Assert.That((loaded.ShowAnnotateBar, loaded.WriteIntoPdf, loaded.DefaultZoom, loaded.SmoothScrolling, loaded.ViewMode, loaded.IsContinuous, loaded.ShowScrollBars, loaded.ShowToolbar, loaded.RememberTabs, loaded.Author), Is.EqualTo((true, false, DefaultZoom.FitWidth, false, ViewMode.Overview, false, false, false, false, "Ann")));
            Assert.That(loaded.Tools[AnnotationKind.Pen], Is.EqualTo(pen));
            Assert.That(loaded.Tools[AnnotationKind.Arrow], Is.EqualTo(ToolStyles.Default[AnnotationKind.Arrow]));
        }
    }

    [TestCase("""{ "Tools": 3 }""")]
    [TestCase("""{ "Tools": { "Pen": 1 } }""")]
    [TestCase("""{ "Tools": { "Pen": { "Color": -1, "Width": 0 }, "Laser": { "Color": 1 } } }""")]
    public void Deserialize_WrongTools_KeepsTheUsualPen(string text) =>
        Assert.That(SettingsStore.Deserialize(text).Tools[AnnotationKind.Pen], Is.EqualTo(ToolStyles.Default[AnnotationKind.Pen]));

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
    [TestCase("""{ "Window": 3 }""")]
    [TestCase("""{ "Window": { "X": 1, "Y": 1, "Width": 0, "Height": 700 } }""")]
    [TestCase("""{ "Window": { "X": 1e300, "Y": 1, "Width": 900, "Height": 700 } }""")]
    public void Deserialize_WrongOrUnknownValues_KeepsDefaults(string text) =>
        Assert.That(SettingsStore.Deserialize(text), Is.EqualTo(new AppSettings()));
}