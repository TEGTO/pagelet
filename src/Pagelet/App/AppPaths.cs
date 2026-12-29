namespace Pagelet.App;

internal static class AppPaths
{
    public static string DataDirectory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "pagelet");

    public static string LogDirectory { get; } = Path.Combine(DataDirectory, "logs");
}