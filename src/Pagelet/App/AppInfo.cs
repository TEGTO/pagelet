namespace Pagelet.App;

internal static class AppInfo
{
    private const string Repository = "https://github.com/TEGTO/pagelet";

    public static string Version { get; } = typeof(AppInfo).Assembly.GetName().Version!.ToString(3);

    // The AGPL asks for the source of exactly this version. Builds without a number are made from a working copy.
    public static string Source { get; } = Version == "0.0.0" ? Repository : $"{Repository}/tree/v{Version}";

    public const string Licence = Repository + "/blob/main/LICENSE";
}