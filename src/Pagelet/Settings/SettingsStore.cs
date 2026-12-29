using System.Text;
using System.Text.Json;

namespace Pagelet.Settings;

// Mapped by hand with JsonDocument/Utf8JsonWriter: in Darkshot, JsonSerializer (even source-generated) added ~0.85 MB to the AOT exe.
internal static class SettingsStore
{
    private static readonly JsonDocumentOptions ReadOptions = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
    private static readonly JsonWriterOptions WriteOptions = new() { Indented = true };

    // Missing file: defaults, silently (first run). Unreadable file: defaults plus a warning; the next save replaces it.
    public static (AppSettings Settings, string? Warning) Load(string path)
    {
        if (!File.Exists(path))
        {
            return (new AppSettings(), null);
        }

        try
        {
            return (Deserialize(File.ReadAllText(path)), null);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return (new AppSettings(), $"Settings file is unreadable, using defaults: {ex.Message}");
        }
    }

    // Written next to the target, then swapped in, so a crash mid-write never leaves a truncated file.
    public static void Save(string path, AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, Serialize(settings));
        File.Move(temporary, path, overwrite: true);
    }

    public static string Serialize(AppSettings settings)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream, WriteOptions))
        {
            json.WriteStartObject();
            json.WriteString(nameof(AppSettings.Theme), settings.Theme.ToString());
            json.WriteBoolean(nameof(AppSettings.DarkPages), settings.DarkPages);
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    // Missing or wrongly typed keys keep their defaults; unknown keys (a newer version's) are ignored.
    public static AppSettings Deserialize(string text)
    {
        using var document = JsonDocument.Parse(text, ReadOptions);
        var json = document.RootElement;
        var defaults = new AppSettings();
        if (json.ValueKind != JsonValueKind.Object)
        {
            return defaults;
        }

        return new AppSettings
        {
            Theme = Enum.TryParse<Theme>(Text(json, nameof(AppSettings.Theme)), ignoreCase: true, out var theme) && Enum.IsDefined(theme) ? theme : defaults.Theme,
            DarkPages = Flag(json, nameof(AppSettings.DarkPages)) ?? defaults.DarkPages,
        };
    }

    private static string? Text(JsonElement json, string name) =>
        json.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool? Flag(JsonElement json, string name) =>
        json.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False ? value.GetBoolean() : null;
}