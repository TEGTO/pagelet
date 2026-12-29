using Pagelet.Navigation;
using Pagelet.Viewer;
using System.Text.Json;

namespace Pagelet.Settings;

// How each document was left, by its path. The most recently closed come first and the oldest are forgotten.
internal sealed class RecentDocuments
{
    public const int MaxCount = 200;

    private const string PathName = "Path";

    private List<(string Path, DocumentState State)> _documents = [];

    public int Count => _documents.Count;

    public DocumentState? Find(string path) => _documents.Find(d => IsSame(d.Path, path)).State;

    public void Remember(string path, DocumentState state)
    {
        _ = _documents.RemoveAll(d => IsSame(d.Path, path));
        _documents.Insert(0, (path, state));
        _documents = [.. _documents.Take(MaxCount)];
    }

    public static (RecentDocuments Documents, string? Warning) Load(string path) => JsonFile.Load(path, Deserialize, new RecentDocuments());

    public void Save(string path) => JsonFile.Save(path, Serialize());

    public string Serialize() => JsonFile.Write(json =>
    {
        json.WriteStartArray();
        foreach (var (path, state) in _documents)
        {
            json.WriteStartObject();
            json.WriteString(PathName, path);
            json.WriteNumber(nameof(Place.Page), state.Place.Page);
            json.WriteNumber(nameof(Place.Offset), state.Place.Offset);
            json.WriteNumber(nameof(DocumentState.Across), state.Across);
            json.WriteString(nameof(Zoom.Mode), state.Zoom.Mode.ToString());
            json.WriteNumber(nameof(Zoom.Factor), state.Zoom.Factor);
            json.WriteNumber(nameof(DocumentState.Rotation), state.Rotation);
            json.WriteEndObject();
        }

        json.WriteEndArray();
    });

    public static RecentDocuments Deserialize(string text)
    {
        using var document = JsonFile.Parse(text);
        var recent = new RecentDocuments();
        if (document.RootElement.ValueKind == JsonValueKind.Array)
        {
            recent._documents.AddRange(document.RootElement.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.Object).Select(Read).OfType<(string, DocumentState)>().Take(MaxCount));
        }

        return recent;
    }

    private static (string Path, DocumentState State)? Read(JsonElement json)
    {
        if (JsonFile.Text(json, PathName) is not { } path)
        {
            return null;
        }

        var place = new Place((int)Math.Clamp(Number(nameof(Place.Page)), 0, int.MaxValue), Number(nameof(Place.Offset)));
        var mode = JsonFile.Name<ZoomMode>(json, nameof(Zoom.Mode)) ?? ZoomMode.FitWidth;
        var zoom = mode == ZoomMode.Custom ? Zoom.Custom((float)Number(nameof(Zoom.Factor), 1)) : new Zoom(mode);
        var quarters = (int)(Number(nameof(DocumentState.Rotation)) / 90 % 4);
        return (path, new DocumentState(place, Number(nameof(DocumentState.Across), 0.5), zoom, (quarters + 4) % 4 * 90));

        double Number(string name, double otherwise = 0) => JsonFile.Number(json, name) ?? otherwise;
    }

    private static bool IsSame(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);
}