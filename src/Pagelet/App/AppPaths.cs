namespace Pagelet.App;

internal static class AppPaths
{
    // Keeps tests and measurements out of the user's own settings and away from a running window.
    private static readonly string? Home = Environment.GetEnvironmentVariable("PAGELET_HOME");

    public static string LogDirectory { get; } = Path.Combine(DataIn(Environment.SpecialFolder.LocalApplicationData), "logs");

    public static string SettingsFile { get; } = Path.Combine(DataIn(Environment.SpecialFolder.ApplicationData), "settings.json");

    public static string RecentDocumentsFile { get; } = Path.Combine(DataIn(Environment.SpecialFolder.ApplicationData), "documents.json");

    public static string SessionFile { get; } = Path.Combine(DataIn(Environment.SpecialFolder.ApplicationData), "session.json");

    // Changes that are not written into their PDF.
    public static string ChangesDirectory { get; } = Path.Combine(DataIn(Environment.SpecialFolder.ApplicationData), "changes");

    // Shared by every copy that should hand its files to the same window.
    public static string InstanceName { get; } = "Pagelet.Instance" + Home?.Replace('\\', '/');

    private static string DataIn(Environment.SpecialFolder folder) => Home ?? Path.Combine(Environment.GetFolderPath(folder), "pagelet");
}