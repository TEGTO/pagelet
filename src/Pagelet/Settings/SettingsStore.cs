using Pagelet.Annotations;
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
        json.WriteString(nameof(AppSettings.DefaultZoom), settings.DefaultZoom.ToString());
        json.WriteString(nameof(AppSettings.ViewMode), settings.ViewMode.ToString());
        json.WriteBoolean(nameof(AppSettings.IsContinuous), settings.IsContinuous);
        json.WriteBoolean(nameof(AppSettings.SmoothScrolling), settings.SmoothScrolling);
        json.WriteBoolean(nameof(AppSettings.ShowScrollBars), settings.ShowScrollBars);
        json.WriteBoolean(nameof(AppSettings.ShowToolbar), settings.ShowToolbar);
        json.WriteBoolean(nameof(AppSettings.RememberTabs), settings.RememberTabs);
        json.WriteString(nameof(AppSettings.Author), settings.Author);
        json.WriteBoolean(nameof(AppSettings.DarkPages), settings.DarkPages);
        json.WriteString(nameof(AppSettings.ThemeBefore), settings.ThemeBefore.ToString());
        json.WriteBoolean(nameof(AppSettings.ShowSidebar), settings.ShowSidebar);
        json.WriteString(nameof(AppSettings.SidebarPanel), settings.SidebarPanel.ToString());
        json.WriteNumber(nameof(AppSettings.SidebarWidth), settings.SidebarWidth);
        json.WriteBoolean(nameof(AppSettings.WriteIntoPdf), settings.WriteIntoPdf);
        json.WriteBoolean(nameof(AppSettings.ShowAnnotateBar), settings.ShowAnnotateBar);
        json.WriteStartObject(nameof(AppSettings.Tools));
        foreach (var kind in settings.Tools.Kinds)
        {
            json.WriteStartObject(kind.ToString());
            json.WriteNumber(nameof(ToolStyle.Color), settings.Tools[kind].Color & 0xFFFFFF);
            json.WriteNumber(nameof(ToolStyle.Width), settings.Tools[kind].Width);
            json.WriteEndObject();
        }

        json.WriteEndObject();
        if (settings.Window is { } window)
        {
            json.WriteStartObject(nameof(AppSettings.Window));
            json.WriteNumber(nameof(WindowPlace.X), window.X);
            json.WriteNumber(nameof(WindowPlace.Y), window.Y);
            json.WriteNumber(nameof(WindowPlace.Width), window.Width);
            json.WriteNumber(nameof(WindowPlace.Height), window.Height);
            json.WriteBoolean(nameof(WindowPlace.IsMaximized), window.IsMaximized);
            json.WriteEndObject();
        }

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
            DefaultZoom = JsonFile.Name<DefaultZoom>(json, nameof(AppSettings.DefaultZoom)) ?? defaults.DefaultZoom,
            ViewMode = JsonFile.Name<ViewMode>(json, nameof(AppSettings.ViewMode)) ?? defaults.ViewMode,
            IsContinuous = JsonFile.Flag(json, nameof(AppSettings.IsContinuous)) ?? defaults.IsContinuous,
            SmoothScrolling = JsonFile.Flag(json, nameof(AppSettings.SmoothScrolling)) ?? defaults.SmoothScrolling,
            ShowScrollBars = JsonFile.Flag(json, nameof(AppSettings.ShowScrollBars)) ?? defaults.ShowScrollBars,
            ShowToolbar = JsonFile.Flag(json, nameof(AppSettings.ShowToolbar)) ?? defaults.ShowToolbar,
            RememberTabs = JsonFile.Flag(json, nameof(AppSettings.RememberTabs)) ?? defaults.RememberTabs,
            Author = JsonFile.Text(json, nameof(AppSettings.Author)) ?? defaults.Author,
            DarkPages = JsonFile.Flag(json, nameof(AppSettings.DarkPages)) ?? defaults.DarkPages,
            ThemeBefore = JsonFile.Name<Theme>(json, nameof(AppSettings.ThemeBefore)) ?? defaults.ThemeBefore,
            ShowSidebar = JsonFile.Flag(json, nameof(AppSettings.ShowSidebar)) ?? defaults.ShowSidebar,
            SidebarPanel = JsonFile.Name<SidebarPanel>(json, nameof(AppSettings.SidebarPanel)) ?? defaults.SidebarPanel,
            SidebarWidth = (float)(JsonFile.Number(json, nameof(AppSettings.SidebarWidth)) ?? defaults.SidebarWidth),
            WriteIntoPdf = JsonFile.Flag(json, nameof(AppSettings.WriteIntoPdf)) ?? defaults.WriteIntoPdf,
            ShowAnnotateBar = JsonFile.Flag(json, nameof(AppSettings.ShowAnnotateBar)) ?? defaults.ShowAnnotateBar,
            Tools = ReadTools(json),
            Window = ReadWindow(json),
        };
    }

    private static WindowPlace? ReadWindow(JsonElement json)
    {
        if (!json.TryGetProperty(nameof(AppSettings.Window), out var saved) || saved.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        return Pixels(nameof(WindowPlace.X)) is { } x && Pixels(nameof(WindowPlace.Y)) is { } y && Pixels(nameof(WindowPlace.Width)) is > 0 and var width && Pixels(nameof(WindowPlace.Height)) is > 0 and var height
            ? new WindowPlace(x, y, width, height, JsonFile.Flag(saved, nameof(WindowPlace.IsMaximized)) ?? false)
            : null;

        int? Pixels(string name) => JsonFile.Number(saved, name) is >= -100_000 and <= 100_000 and var number ? (int)number : null;
    }

    private static ToolStyles ReadTools(JsonElement json)
    {
        var tools = ToolStyles.Default;
        if (!json.TryGetProperty(nameof(AppSettings.Tools), out var saved) || saved.ValueKind != JsonValueKind.Object)
        {
            return tools;
        }

        foreach (var kind in ToolStyles.Default.Kinds)
        {
            if (saved.TryGetProperty(kind.ToString(), out var style) && style.ValueKind == JsonValueKind.Object)
            {
                var color = JsonFile.Number(style, nameof(ToolStyle.Color)) is >= 0 and <= 0xFFFFFF and var number ? 0xFF000000 | (uint)number : tools[kind].Color;
                var width = JsonFile.Number(style, nameof(ToolStyle.Width)) is > 0 and <= 100 and var points ? (float)points : tools[kind].Width;
                tools = tools.With(kind, new ToolStyle(color, width));
            }
        }

        return tools;
    }
}