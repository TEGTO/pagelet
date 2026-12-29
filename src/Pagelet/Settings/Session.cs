using System.Text.Json;

namespace Pagelet.Settings;

// The tabs that were open when the window was closed. Active is the one on screen.
internal sealed record Session(IReadOnlyList<string> Paths, int Active)
{
    public static Session Empty { get; } = new([], 0);

    public string? ActivePath => Paths.Count == 0 ? null : Paths[Active];

    public static (Session Session, string? Warning) Load(string path) => JsonFile.Load(path, Deserialize, Empty);

    public void Save(string path) => JsonFile.Save(path, Serialize());

    public string Serialize() => JsonFile.Write(json =>
    {
        json.WriteStartObject();
        json.WriteNumber(nameof(Active), Active);
        json.WriteStartArray(nameof(Paths));
        foreach (var path in Paths)
        {
            json.WriteStringValue(path);
        }

        json.WriteEndArray();
        json.WriteEndObject();
    });

    public static Session Deserialize(string text)
    {
        using var document = JsonFile.Parse(text);
        var json = document.RootElement;
        if (json.ValueKind != JsonValueKind.Object || !json.TryGetProperty(nameof(Paths), out var paths) || paths.ValueKind != JsonValueKind.Array)
        {
            return Empty;
        }

        string[] found = [.. paths.EnumerateArray().Where(p => p.ValueKind == JsonValueKind.String).Select(p => p.GetString()!).Where(p => p.Length > 0)];
        return new Session(found, (int)Math.Clamp(JsonFile.Number(json, nameof(Active)) ?? 0, 0, Math.Max(0, found.Length - 1)));
    }
}