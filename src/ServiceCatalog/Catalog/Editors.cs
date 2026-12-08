using System.Text.Json;
using System.Text.Json.Nodes;
using ServiceCatalog.Graph;

namespace ServiceCatalog.Catalog;

public sealed record EditOption(string Value, string Label);

public sealed class EditField
{
    public required string Key { get; init; }
    public required string Label { get; init; }
    public string Value { get; set; } = "";
    public IReadOnlyList<EditOption>? Options { get; init; }
    public bool Multiline { get; init; }
}

/// <summary>
/// An editable configuration item: its fields and how to write them back. One item can span several files
/// (a node's label lives in its view file, its description in appspec.node-details.json).
/// </summary>
public sealed class EditTarget
{
    public required IReadOnlyList<string> Files { get; init; }
    public required List<EditField> Fields { get; init; }
    public required Action<IReadOnlyDictionary<string, JsonNode>, IReadOnlyDictionary<string, string>> Apply { get; init; }

    /// <summary>Renaming a class changes its diagram id; this returns the id to keep selected after saving.</summary>
    public Func<IReadOnlyDictionary<string, string>, string>? NextId { get; init; }
}

public static class Editors
{
    private static readonly string[] EdgeDetailFields = ["condition", "dataModel", "role", "delivery"];

    public static EditTarget? For(CatalogSnapshot snapshot, GraphNode? node, GraphEdge? edge, TypeSet types)
    {
        if (edge is not null)
        {
            return snapshot.Raw.TryGetValue(edge.SourceFile, out var view) && FindEdge(view, edge.RelationshipId) is not null
                ? EdgeEditor(snapshot, edge.SourceFile, edge.RelationshipId, types)
                : null;
        }
        if (node is null) return null;
        if (node.Kind == "component") return ComponentEditor(snapshot, node.Id);
        if (node.Kind == "code") return CodeEditor(snapshot.Raw[ConfigFiles.CodeFlows], node);
        var file = node.SourceFile ?? ConfigFiles.Catalog;
        return snapshot.Raw.TryGetValue(file, out var nodesFile) && FindById(nodesFile["nodes"], node.Id) is not null
            ? NodeEditor(snapshot, file, node.Id)
            : null;
    }

    // ---------- Nodes: label/type/group in the view file, the rest in appspec.node-details.json ----------

    private static EditTarget NodeEditor(CatalogSnapshot snapshot, string file, string id)
    {
        var view = FindById(snapshot.Raw[file]["nodes"], id)!;
        var details = Details(snapshot, ConfigFiles.NodeDetails, id);
        string Detail(string key) => Str(view, key) ?? Str(details, key) ?? "";

        var fields = new List<EditField>
        {
            Text("label", "Label", Str(view, "label") ?? ""),
            Text("type", "Type (node type)", Str(view, "type") ?? ""),
            Text("description", "Description", Detail("description"), multiline: true),
            Text("status", "Status", Detail("status")),
        };
        var environments = (view["environments"] ?? details?["environments"]) as JsonObject ?? [];
        foreach (var (envId, environment) in environments)
        {
            fields.Add(Text($"env.{envId}.http", $"{envId} HTTP address", Str(environment, "http") ?? ""));
            fields.Add(Text($"env.{envId}.grpc", $"{envId} gRPC address", Str(environment, "grpc") ?? ""));
            fields.Add(Text($"env.{envId}.access", $"{envId} access note", Str(environment, "access") ?? "", multiline: true));
        }

        return new EditTarget
        {
            Files = [file, ConfigFiles.NodeDetails],
            Fields = fields,
            Apply = (docs, values) =>
            {
                if (FindById(docs[file]["nodes"], id) is not JsonObject target) throw new InvalidOperationException($"Node {id} was not found in {file}.");
                Assign(target, "label", values["label"]);
                Assign(target, "type", values["type"]);
                var shared = Entry(docs[ConfigFiles.NodeDetails], id);
                // A value written inline on the node stays inline; everything else goes to the shared details.
                SetDetail(target, shared, "description", values["description"]);
                SetDetail(target, shared, "status", values["status"] == "present" ? "" : values["status"]);
                if ((target["environments"] ?? shared["environments"]) is JsonObject targetEnvironments)
                {
                    foreach (var (envId, environment) in targetEnvironments.ToList())
                    {
                        if (environment is not JsonObject env) continue;
                        foreach (var key in new[] { "http", "grpc", "access" }) Assign(env, key, values[$"env.{envId}.{key}"]);
                    }
                }
                RemoveIfEmpty(docs[ConfigFiles.NodeDetails], id);
            },
        };
    }

    // ---------- Edges: source/target/type/label in the view file, the rest in appspec.edge-details.json ----------

    private static EditTarget EdgeEditor(CatalogSnapshot snapshot, string file, string id, TypeSet types)
    {
        var view = FindEdge(snapshot.Raw[file], id)!;
        var details = Details(snapshot, ConfigFiles.EdgeDetails, id);
        string Detail(string key) => Str(view, key) ?? Str(details, key) ?? "";

        var nodeOptions = (snapshot.Raw[file]["nodes"]?.AsArray() ?? [])
            .Select(n => new EditOption(Str(n, "id") ?? "", Str(n, "label") is { Length: > 0 } label ? $"{label} ({Str(n, "id")})" : Str(n, "id") ?? ""))
            .ToList();
        var fields = new List<EditField>
        {
            Select("source", "Source", Str(view, "source") ?? "", nodeOptions),
            Select("target", "Target", Str(view, "target") ?? "", nodeOptions),
            Select("type", "Type", Str(view, "type") ?? "", types.RelationshipOrder.Where(t => t != "code").Select(t => new EditOption(t, types.Relationship(t).Label)).ToList()),
            Text("label", "Label (channel / topic / key)", Str(view, "label") ?? "", multiline: true),
            Select("role", "Role", Detail("role"), Same("producer", "consumer", "read-write", "calls")),
            Select("delivery", "Delivery", Detail("delivery"), Same("async", "sync")),
            Text("condition", "Condition", Detail("condition"), multiline: true),
            Text("dataModel", "Data model", Detail("dataModel"), multiline: true),
        };
        var extra = ExtraDetails(view).Concat(ExtraDetails(details)).DistinctBy(p => p.Key).ToList();
        fields.AddRange(extra.Select(p => Text($"details.{p.Key}", DetailLabel(p.Key), p.Value, multiline: true)));

        return new EditTarget
        {
            Files = [file, ConfigFiles.EdgeDetails],
            Fields = fields,
            Apply = (docs, values) =>
            {
                if (FindEdge(docs[file], id) is not JsonObject target) throw new InvalidOperationException($"Edge {id} was not found in {file}.");
                foreach (var key in new[] { "source", "target", "type", "label" }) Assign(target, key, values[key]);
                var shared = Entry(docs[ConfigFiles.EdgeDetails], id);
                foreach (var key in EdgeDetailFields) SetDetail(target, shared, key, values[key]);
                foreach (var (key, _) in extra)
                {
                    if (!values.TryGetValue($"details.{key}", out var value)) continue;
                    if (target["details"] is JsonObject inlineNested && inlineNested.ContainsKey(key)) inlineNested[key] = value;
                    else if (shared["details"] is JsonObject sharedNested && sharedNested.ContainsKey(key)) sharedNested[key] = value;
                    else SetDetail(target, shared, key, value);
                }
                RemoveIfEmpty(docs[ConfigFiles.EdgeDetails], id);
            },
        };
    }

    // ---------- Components: label in appspec.components.json, description and classes in node details ----------

    private static EditTarget? ComponentEditor(CatalogSnapshot snapshot, string id)
    {
        if (FindById(snapshot.Raw[ConfigFiles.Architecture]["nodes"], id) is not JsonObject view) return null;
        var details = Details(snapshot, ConfigFiles.NodeDetails, id);
        var classes = view["classes"] ?? details?["classes"] ?? new JsonObject();
        return new EditTarget
        {
            Files = [ConfigFiles.Architecture, ConfigFiles.NodeDetails],
            Fields =
            [
                Text("label", "Label", Str(view, "label") ?? ""),
                Text("description", "Description", Str(view, "description") ?? Str(details, "description") ?? "", multiline: true),
                Text("classes", "Classes JSON ({ \"Class\": [\"Method\"] })", CatalogJson.FormatReadable(classes).TrimEnd(), multiline: true),
            ],
            Apply = (docs, values) =>
            {
                if (FindById(docs[ConfigFiles.Architecture]["nodes"], id) is not JsonObject target) throw new InvalidOperationException($"Component {id} was not found in {ConfigFiles.Architecture}.");
                JsonNode? parsed;
                try { parsed = JsonNode.Parse(values["classes"]); }
                catch (JsonException error) { throw new InvalidOperationException($"Classes JSON is invalid: {error.Message}"); }
                if (parsed is not JsonObject parsedClasses || parsedClasses.Any(p => p.Value is not JsonArray))
                {
                    throw new InvalidOperationException("Classes JSON must look like { \"ClassName\": [\"Method\", ...] }.");
                }
                Assign(target, "label", values["label"]);
                var shared = Entry(docs[ConfigFiles.NodeDetails], id);
                SetDetail(target, shared, "description", values["description"]);
                if (target.ContainsKey("classes")) target["classes"] = parsedClasses;
                else shared["classes"] = parsedClasses;
                RemoveIfEmpty(docs[ConfigFiles.NodeDetails], id);
            },
        };
    }

    // ---------- Code classes: { "Class": ["Method"] } maps in appspec.code.json ----------

    private static EditTarget? CodeEditor(JsonNode code, GraphNode node)
    {
        if (node.ContainerId is null || node.Via is null || string.IsNullOrEmpty(node.Name)) return null;
        var role = node.RoleLabel == "Writer" ? "writer" : "reader";
        var maps = ClassMaps(code, node.ContainerId, node.Via, role).Where(m => m.ContainsKey(node.Name)).ToList();
        if (maps.Count == 0) return null;
        var methods = maps.SelectMany(m => m[node.Name]?.AsArray().Select(x => x?.ToString() ?? "") ?? []).Distinct();

        static List<string> SplitMethods(string value) =>
            value.Split(',').Select(m => m.Trim()).Where(m => m.Length > 0).ToList();

        return new EditTarget
        {
            Files = [ConfigFiles.CodeFlows],
            Fields =
            [
                Text("name", "Class name", node.Name),
                Text("methods", "Methods", string.Join(", ", methods), multiline: true),
            ],
            Apply = (docs, values) =>
            {
                var name = values["name"].Trim();
                if (name.Length == 0) throw new InvalidOperationException("Class name is required.");
                var nextMethods = new JsonArray(SplitMethods(values["methods"]).Select(m => (JsonNode?)JsonValue.Create(m)).ToArray());
                foreach (var map in ClassMaps(docs[ConfigFiles.CodeFlows], node.ContainerId, node.Via, role).Where(m => m.ContainsKey(node.Name)))
                {
                    RenameKey(map, node.Name, name, nextMethods.DeepClone());
                }
            },
            NextId = values => ViewBuilder.CodeNodeId(node.Via, role, node.ContainerId, values["name"].Trim()),
        };
    }

    /// <summary>The class maps a code-view class can come from: the container's classes for the type, and its cache flows.</summary>
    private static List<JsonObject> ClassMaps(JsonNode code, string containerId, string via, string role)
    {
        var maps = new List<JsonObject>();
        if (via == "redis")
        {
            foreach (var flow in code["cache"]?.AsArray() ?? [])
            {
                if (flow is not null && Str(flow, "container") == containerId && flow[role == "writer" ? "writers" : "readers"] is JsonObject map) maps.Add(map);
            }
        }
        if (code["classes"]?[containerId]?[via] is JsonObject side)
        {
            var keys = via == "http"
                ? role == "writer" ? new[] { "callers" } : ["handlers", "acl"]
                : role == "writer" ? ["writers"] : ["readers"];
            maps.AddRange(keys.Select(k => side[k]).OfType<JsonObject>());
        }
        return maps;
    }

    /// <summary>Renames a property in place, keeping its position.</summary>
    private static void RenameKey(JsonObject map, string from, string to, JsonNode value)
    {
        var entries = map.Select(p => (Key: p.Key == from ? to : p.Key, Value: p.Key == from ? value : p.Value?.DeepClone())).ToList();
        map.Clear();
        foreach (var (key, entryValue) in entries) map[key] = entryValue;
    }

    // ---------- Helpers ----------

    private static JsonNode? Details(CatalogSnapshot snapshot, string file, string id) =>
        snapshot.Raw.TryGetValue(file, out var doc) ? doc[id] : null;

    /// <summary>The shared details entry for an id, created when missing.</summary>
    private static JsonObject Entry(JsonNode doc, string id)
    {
        var root = doc.AsObject();
        if (root[id] is not JsonObject entry) root[id] = entry = [];
        return entry;
    }

    private static void RemoveIfEmpty(JsonNode doc, string id)
    {
        if (doc[id] is JsonObject { Count: 0 }) doc.AsObject().Remove(id);
    }

    private static void SetDetail(JsonObject inline, JsonObject shared, string key, string value)
    {
        if (inline.ContainsKey(key)) inline[key] = value;
        else if (value.Length > 0) shared[key] = value;
        else shared.Remove(key);
    }

    private static IEnumerable<KeyValuePair<string, string>> ExtraDetails(JsonNode? node)
    {
        if (node is not JsonObject o) yield break;
        if (o["details"] is JsonObject nested) foreach (var (key, value) in nested) yield return new(key, value?.ToString() ?? "");
        foreach (var (key, value) in o)
        {
            if (key is "id" or "source" or "target" or "type" or "label" or "details" || EdgeDetailFields.Contains(key)) continue;
            yield return new(key, value?.ToString() ?? "");
        }
    }

    // An empty value does not add a key the file did not have (custom views may inherit labels from appspec.containers.json).
    private static void Assign(JsonObject target, string key, string value)
    {
        if (value.Length > 0 || target.ContainsKey(key)) target[key] = value;
    }

    private static JsonNode? FindById(JsonNode? array, string id) =>
        array?.AsArray().FirstOrDefault(n => n is not null && Str(n, "id") == id);

    private static JsonNode? FindEdge(JsonNode doc, string id) =>
        doc["edges"]?.AsArray().FirstOrDefault(e => e is not null && SpecFormat.EdgeId(e) == id);

    private static string? Str(JsonNode? node, string key) => SpecFormat.Str(node, key);

    private static EditField Text(string key, string label, string value, bool multiline = false) =>
        new() { Key = key, Label = label, Value = value, Multiline = multiline };

    // Keeps a value that is not in the list selectable, so saving never silently changes it.
    private static EditField Select(string key, string label, string value, List<EditOption> options) => new()
    {
        Key = key,
        Label = label,
        Value = value,
        Options = string.IsNullOrEmpty(value) || options.Any(o => o.Value == value) ? options : [new(value, value), .. options],
    };

    private static List<EditOption> Same(params string[] values) => values.Select(v => new EditOption(v, v)).ToList();

    private static string DetailLabel(string key) => key switch
    {
        "keys" => "Cache key",
        "cachedValue" => "Cached value",
        "reason" => "Reason",
        "triggeringEvent" => "Triggering event",
        "payload" => "Payload",
        _ => key,
    };
}
