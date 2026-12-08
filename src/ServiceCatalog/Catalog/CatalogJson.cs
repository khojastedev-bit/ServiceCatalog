using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ServiceCatalog.Catalog;

public static class CatalogJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        IndentSize = 2,
        NewLine = "\n",
        // Hand-edited files may carry // comments and trailing commas.
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        // Keep Persian text readable in the files, as JSON.stringify did.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly JsonDocumentOptions DocumentOptions = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    /// <summary>Generated files keep the plain indented layout; everything people edit uses the compact readable layout.</summary>
    private static readonly HashSet<string> GeneratedFiles = [ConfigFiles.Templates, ConfigFiles.Examples];

    /// <summary>Items up to this length are written on one line.</summary>
    private const int InlineWidth = 240;

    public static JsonNode ReadNode(string path) =>
        JsonNode.Parse(File.ReadAllText(path), documentOptions: DocumentOptions)
        ?? throw new InvalidDataException($"{Path.GetFileName(path)} is empty.");

    public static T Read<T>(string path) where T : new() =>
        JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options) ?? new T();

    public static T To<T>(JsonNode node) where T : new() => node.Deserialize<T>(Options) ?? new T();

    // Matches `${JSON.stringify(value, null, 2)}\n` so diffs stay small.
    public static string Format(JsonNode node) => node.ToJsonString(Options) + "\n";

    public static string Format<T>(T value) => JsonSerializer.Serialize(value, Options) + "\n";

    public static void Write(string path, JsonNode node) =>
        File.WriteAllText(path, GeneratedFiles.Contains(Path.GetFileName(path)) ? Format(node) : FormatReadable(node));

    /// <summary>
    /// Indented JSON where every short object or list of plain values stays on one line, so a node or edge
    /// reads as a single line: { "id": "orders", "label": "Orders", "type": "service", "group": "core" }
    /// </summary>
    public static string FormatReadable(JsonNode node)
    {
        var builder = new StringBuilder();
        WriteNode(builder, node, 0);
        return builder.Append('\n').ToString();
    }

    private static void WriteNode(StringBuilder builder, JsonNode? node, int depth)
    {
        if (Inline(node) is { } inline && inline.Length + depth * 2 <= InlineWidth)
        {
            builder.Append(inline);
            return;
        }
        var indent = new string(' ', (depth + 1) * 2);
        var closing = new string(' ', depth * 2);
        switch (node)
        {
            case JsonObject obj:
                builder.Append("{\n");
                var i = 0;
                foreach (var (key, value) in obj)
                {
                    builder.Append(indent).Append(JsonSerializer.Serialize(key, Options)).Append(": ");
                    WriteNode(builder, value, depth + 1);
                    builder.Append(++i < obj.Count ? ",\n" : "\n");
                }
                builder.Append(closing).Append('}');
                break;
            case JsonArray array:
                builder.Append("[\n");
                for (var j = 0; j < array.Count; j++)
                {
                    builder.Append(indent);
                    WriteNode(builder, array[j], depth + 1);
                    builder.Append(j + 1 < array.Count ? ",\n" : "\n");
                }
                builder.Append(closing).Append(']');
                break;
            default:
                builder.Append(node?.ToJsonString(Options) ?? "null");
                break;
        }
    }

    /// <summary>The one-line form of a value, or null when it holds nested objects/lists that are not empty.</summary>
    private static string? Inline(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                if (obj.Count == 0) return "{}";
                if (obj.Any(p => p.Value is JsonObject { Count: > 0 } || p.Value is JsonArray a && a.Any(x => x is JsonObject or JsonArray))) return null;
                return "{ " + string.Join(", ", obj.Select(p => $"{JsonSerializer.Serialize(p.Key, Options)}: {Inline(p.Value) ?? p.Value?.ToJsonString(Options)}")) + " }";
            case JsonArray array:
                if (array.Count == 0) return "[]";
                if (array.Any(x => x is JsonObject or JsonArray)) return null;
                return "[" + string.Join(", ", array.Select(x => x?.ToJsonString(Options) ?? "null")) + "]";
            default:
                return node?.ToJsonString(Options) ?? "null";
        }
    }
}
