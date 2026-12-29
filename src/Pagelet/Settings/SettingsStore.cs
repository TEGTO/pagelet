using System.Text.Json;

namespace Pagelet.Settings;

internal static class SettingsStore
{
    public static (AppSettings Settings, string? Warning) Load(string path) => JsonFile.Load(path, Deserialize, new AppSettings());

    public static void Save(string path, AppSettings settings) => JsonFile.Save(path, Serialize(settings));

    public static string Serialize(AppSettings settings) => JsonFile.Write(json =>
    {
        json.WriteStartObject();
        json.WriteString(nameof(AppSettings.Theme), settings.Theme.ToString());
        json.WriteBoolean(nameof(AppSettings.DarkPages), settings.DarkPages);
        json.WriteBoolean(nameof(AppSettings.ShowSidebar), settings.ShowSidebar);
        json.WriteString(nameof(AppSettings.SidebarPanel), settings.SidebarPanel.ToString());
        json.WriteNumber(nameof(AppSettings.SidebarWidth), settings.SidebarWidth);
        json.WriteEndObject();
    });

    // Missing or wrongly typed keys keep their defaults; unknown keys (a newer version's) are ignored.
    public static AppSettings Deserialize(string text)
    {
        using var document = JsonFile.Parse(text);
        var json = document.RootElement;
        var defaults = new AppSettings();
        if (json.ValueKind != JsonValueKind.Object)
        {
            return defaults;
        }

        return new AppSettings
        {
            Theme = JsonFile.Name<Theme>(json, nameof(AppSettings.Theme)) ?? defaults.Theme,
            DarkPages = JsonFile.Flag(json, nameof(AppSettings.DarkPages)) ?? defaults.DarkPages,
            ShowSidebar = JsonFile.Flag(json, nameof(AppSettings.ShowSidebar)) ?? defaults.ShowSidebar,
            SidebarPanel = JsonFile.Name<SidebarPanel>(json, nameof(AppSettings.SidebarPanel)) ?? defaults.SidebarPanel,
            SidebarWidth = (float)(JsonFile.Number(json, nameof(AppSettings.SidebarWidth)) ?? defaults.SidebarWidth),
        };
    }
}