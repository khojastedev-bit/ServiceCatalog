using System.Text.Json.Nodes;

namespace ServiceCatalog.Catalog;

/// <summary>
/// The configs/ file format. Files are written for people: a view file holds only the diagram itself,
/// everything else lives in shared files keyed by id.
/// <code>
/// appspec.containers.json      { "groups": { "core": "Core services" },
///                                "nodes": [ { "id": "orders", "label": "Orders", "type": "service", "group": "core" } ],
///                                "edges": [ { "id": "orders-db", "source": "orders", "target": "orders-db", "type": "sql", "label": "OrdersDbContext" } ] }
/// appspec.node-details.json    { "orders": { "description": "...", "status": "placeholder", "environments": { "local": { "http": "..." } } } }
/// appspec.edge-details.json    { "orders-db": { "condition": "...", "dataModel": "Order", "role": "read-write", "delivery": "sync" } }
/// appspec.styles.json          { "nodeTypes": { "database": { "shape": "cylinder" } }, "edgeTypes": { "sql": { "color": "#2563eb" } } }
/// </code>
/// Any detail may also be written inline on a node or edge in its view file; inline values win. This class maps
/// the files to the internal models (the shapes the views are built from) and back.
/// </summary>
public static class SpecFormat
{
    // ------------------------------------------------------------------ Field names

    private static readonly HashSet<string> NodeCoreKeys = ["id", "label", "type", "group"];
    private static readonly HashSet<string> EdgeCoreKeys = ["id", "source", "target", "type", "label"];
    private static readonly HashSet<string> EdgeDetailKeys = ["condition", "dataModel", "role", "delivery", "details"];

    /// <summary>Old field names in rules' requiredRelationshipFields, mapped to the current ones.</summary>
    public static readonly IReadOnlyDictionary<string, string> RenamedEdgeFields = new Dictionary<string, string>
    {
        ["from"] = "source", ["to"] = "target", ["via"] = "type", ["channel"] = "label",
    };

    /// <summary>The previous file shapes (nested layers/relationships/sides...), which `migrate` converts.</summary>
    public static string? LegacyReason(string file, JsonNode node)
    {
        if (node is not JsonObject o) return null;
        return file switch
        {
            ConfigFiles.Context when o.ContainsKey("actorLayers") || o.ContainsKey("displayNames") || o.ContainsKey("externalLayers") => "context uses actorLayers/displayNames",
            ConfigFiles.Architecture when o.ContainsKey("containers") => "components are nested under containers",
            ConfigFiles.CodeFlows when o.ContainsKey("sides") || o.ContainsKey("redis") => "code uses sides/redis",
            _ when ConfigFiles.IsViewFile(file) && (o.ContainsKey("relationships") || o.ContainsKey("layers") || o.ContainsKey("relationshipTypes")) => "uses layers/relationships",
            _ => null,
        };
    }

    // ================================================================== Reading

    public sealed class Loaded
    {
        public required Dictionary<string, JsonNode> Raw { get; init; }
        public required AppContextDocument Context { get; init; }
        public required CatalogDocument Catalog { get; init; }
        public required ArchitectureDocument Architecture { get; init; }
        public required CodeFlowsDocument Flows { get; init; }
        public required Dictionary<string, DiagramDocument> Diagrams { get; init; }

        /// <summary>Custom view files whose nodes and edges are read like app.containers.json (includes a context file with nodes).</summary>
        public required IReadOnlyList<string> DiagramFiles { get; init; }
    }

    /// <summary>Reads a configs folder into the internal models. Text is not normalized for display here.</summary>
    public static Loaded Read(string configDir)
    {
        var raw = new Dictionary<string, JsonNode>();
        JsonNode Doc(string file)
        {
            if (!raw.TryGetValue(file, out var node)) raw[file] = node = ConfigFiles.ReadNodeOrEmpty(configDir, file);
            return node;
        }
        foreach (var file in ConfigFiles.Editable) Doc(file);

        var legacy = ViewDiscovery.FacetFiles(configDir)
            .Select(f => (File: f, Reason: LegacyReason(f, CatalogJson.ReadNode(Path.Combine(configDir, f)))))
            .Where(x => x.Reason is not null)
            .ToList();
        if (legacy.Count > 0)
        {
            throw new InvalidOperationException(
                $"These files use the previous format ({string.Join("; ", legacy.Select(l => $"{l.File}: {l.Reason}"))}). Run `service-catalog migrate` to convert them.");
        }

        var nodeDetails = Doc(ConfigFiles.NodeDetails) as JsonObject ?? [];
        var edgeDetails = Doc(ConfigFiles.EdgeDetails) as JsonObject ?? [];
        var styles = ConfigFiles.ReadNodeOrEmpty(configDir, ConfigFiles.Styles);
        var (globalNodeTypes, globalEdgeTypes) = ReadStyles(styles);

        // Context: settings only, or a diagram of its own when it lists nodes.
        var contextNode = ConfigFiles.ReadNodeOrEmpty(configDir, ConfigFiles.Context);
        var contextIsDiagram = contextNode["nodes"] is JsonArray;
        var context = ReadContext(contextNode);

        var containersNode = Doc(ConfigFiles.Catalog);
        var catalog = new CatalogDocument
        {
            Layers = ReadGroups(containersNode),
            Nodes = ReadNodes(containersNode, nodeDetails),
            Relationships = ReadEdges(containersNode, edgeDetails),
            NodeTypes = globalNodeTypes,
            RelationshipTypes = globalEdgeTypes,
        };

        var architecture = ReadComponents(Doc(ConfigFiles.Architecture), nodeDetails);
        var flows = ReadCode(Doc(ConfigFiles.CodeFlows));

        var diagramFiles = ViewDiscovery.DiagramFiles(configDir).ToList();
        if (contextIsDiagram) diagramFiles.Insert(0, ConfigFiles.Context);
        var diagrams = new Dictionary<string, DiagramDocument>();
        foreach (var file in diagramFiles)
        {
            var node = file == ConfigFiles.Context ? contextNode : Doc(file);
            raw[file] = node;
            var (viewNodeTypes, viewEdgeTypes) = ReadStyles(node["styles"]);
            diagrams[file] = new DiagramDocument
            {
                Label = Str(node, "name"),
                Title = Str(node, "title"),
                Order = node["order"] is JsonValue order && order.TryGetValue<int>(out var value) ? value : null,
                Focus = Str(node, "focus"),
                Layers = ReadGroups(node),
                Nodes = ReadNodes(node, nodeDetails),
                Relationships = ReadEdges(node, edgeDetails),
                NodeTypes = viewNodeTypes,
                RelationshipTypes = viewEdgeTypes,
            };
        }

        return new Loaded
        {
            Raw = raw,
            Context = context,
            Catalog = catalog,
            Architecture = architecture,
            Flows = flows,
            Diagrams = diagrams,
            DiagramFiles = diagramFiles,
        };
    }

    private static AppContextDocument ReadContext(JsonNode node)
    {
        var defaults = new AppContextDocument();
        var system = node["system"];
        return new AppContextDocument
        {
            Title = Str(node, "title") ?? defaults.Title,
            System = new SystemDefinition
            {
                Id = Str(system, "id") ?? defaults.System.Id,
                Name = Str(system, "label") ?? defaults.System.Name,
                Label = Str(system, "caption"),
                Description = Str(system, "description"),
            },
            Sections = new ContextSections
            {
                Actors = Str(node["sections"], "actors") ?? defaults.Sections.Actors,
                System = Str(node["sections"], "system") ?? defaults.Sections.System,
                External = Str(node["sections"], "external") ?? defaults.Sections.External,
            },
            ActorLayers = Strings(node["actors"]) ?? defaults.ActorLayers,
            ExternalLayers = Strings(node["external"]) ?? defaults.ExternalLayers,
        };
    }

    private static (Dictionary<string, NodeTypeDefinition>, Dictionary<string, RelationshipTypeDefinition>) ReadStyles(JsonNode? node) =>
        (node?["nodeTypes"] is JsonObject n ? CatalogJson.To<Dictionary<string, NodeTypeDefinition>>(n) : [],
         node?["edgeTypes"] is JsonObject e ? CatalogJson.To<Dictionary<string, RelationshipTypeDefinition>>(e) : []);

    /// <summary>"groups": { "core": "Core services", "provider": { "title": "Providers", "style": "provider" } } — columns, left to right.</summary>
    private static List<LayerDefinition> ReadGroups(JsonNode? node)
    {
        var layers = new List<LayerDefinition>();
        foreach (var (id, value) in node?["groups"] as JsonObject ?? [])
        {
            layers.Add(value is JsonObject o
                ? new LayerDefinition { Id = id, Title = Str(o, "title"), Style = Str(o, "style") }
                : new LayerDefinition { Id = id, Title = value?.ToString() });
        }
        return layers;
    }

    private static List<CatalogNode> ReadNodes(JsonNode? node, JsonObject details)
    {
        var nodes = new List<CatalogNode>();
        foreach (var item in node?["nodes"] as JsonArray ?? [])
        {
            if (item is not JsonObject n) continue;
            var id = Str(n, "id") ?? "";
            string? Detail(string key) => Str(n, key) ?? Str(details[id], key);
            nodes.Add(new CatalogNode
            {
                Id = id,
                Name = Str(n, "label"),
                Kind = Str(n, "type"),
                Layer = Str(n, "group"),
                Status = Detail("status"),
                Description = Detail("description"),
                Environments = ReadEnvironments(n["environments"] ?? details[id]?["environments"]),
                Topic = Detail("topic"),
                // "group" on the node itself is the column. The consumer group lives in node details.
                ConsumerGroup = Str(details[id], "group"),
            });
        }
        return nodes;
    }

    private static List<EnvironmentAccess>? ReadEnvironments(JsonNode? node) =>
        node is not JsonObject environments
            ? null
            : environments.Select(p => new EnvironmentAccess
            {
                Id = p.Key,
                Name = Str(p.Value, "name") ?? DisplayText.Humanize(p.Key),
                Http = Str(p.Value, "http"),
                Grpc = Str(p.Value, "grpc"),
                Access = Str(p.Value, "access"),
            }).ToList();

    /// <summary>An edge without an id gets "type:source->target".</summary>
    public static string EdgeId(JsonNode edge) =>
        Str(edge, "id") ?? $"{Str(edge, "type")}:{Str(edge, "source")}->{Str(edge, "target")}";

    private static List<Relationship> ReadEdges(JsonNode? node, JsonObject details)
    {
        var edges = new List<Relationship>();
        foreach (var item in node?["edges"] as JsonArray ?? [])
        {
            if (item is not JsonObject e) continue;
            var id = EdgeId(e);
            var shared = details[id] as JsonObject;
            string? Detail(string key) => Str(e, key) ?? Str(shared, key);

            // Everything that is not a core or known detail field is a type-specific detail (e.g. cache keys).
            Dictionary<string, string?>? extra = null;
            void Collect(JsonObject? source)
            {
                if (source is null) return;
                if (source["details"] is JsonObject nested)
                {
                    extra ??= [];
                    foreach (var (key, value) in nested) extra.TryAdd(key, value?.ToString());
                }
                foreach (var (key, value) in source)
                {
                    if (EdgeCoreKeys.Contains(key) || EdgeDetailKeys.Contains(key)) continue;
                    extra ??= [];
                    extra.TryAdd(key, value?.ToString());
                }
            }
            Collect(e);
            Collect(shared);

            edges.Add(new Relationship
            {
                Id = id,
                From = Str(e, "source") ?? "",
                To = Str(e, "target") ?? "",
                Via = Str(e, "type"),
                Channel = Str(e, "label"),
                Role = Detail("role"),
                Condition = Detail("condition"),
                DataModel = Detail("dataModel"),
                Delivery = Detail("delivery"),
                Details = extra,
            });
        }
        return edges;
    }

    /// <summary>appspec.components.json: "nodes" with "group" = the container id; descriptions and classes in node details.</summary>
    private static ArchitectureDocument ReadComponents(JsonNode node, JsonObject details)
    {
        var architecture = new ArchitectureDocument();
        foreach (var item in node["nodes"] as JsonArray ?? [])
        {
            if (item is not JsonObject n) continue;
            var id = Str(n, "id") ?? "";
            var container = Str(n, "group") ?? "";
            if (!architecture.Containers.TryGetValue(container, out var definition)) architecture.Containers[container] = definition = new();
            definition.Components.Add(new ComponentDefinition
            {
                Id = id,
                Name = Str(n, "label"),
                Description = Str(n, "description") ?? Str(details[id], "description"),
                Classes = ReadClasses(n["classes"] ?? details[id]?["classes"]),
            });
        }
        return architecture;
    }

    /// <summary>{ "ClassName": ["Method", ...] } — the readable form of a class list.</summary>
    private static List<Participant>? ReadClasses(JsonNode? node) =>
        node is not JsonObject classes
            ? null
            : classes.Select(p => new Participant { Name = p.Key, Methods = Strings(p.Value) ?? [] }).ToList();

    private static CodeFlowsDocument ReadCode(JsonNode node)
    {
        var flows = new CodeFlowsDocument();
        foreach (var (container, vias) in node["classes"] as JsonObject ?? [])
        {
            var side = flows.Sides[container] = [];
            foreach (var (via, roles) in vias as JsonObject ?? [])
            {
                var byRole = side[via] = [];
                foreach (var (role, classes) in roles as JsonObject ?? []) byRole[role] = ReadClasses(classes) ?? [];
            }
        }
        flows.Redis = ReadFlows(node["cache"], "key");
        flows.Kafka = ReadFlows(node["flows"]?["kafka"], "channel");
        flows.Sql = ReadFlows(node["flows"]?["sql"], "channel");
        flows.Http = ReadFlows(node["flows"]?["http"], "channel");
        return flows;
    }

    private static List<CacheFlow> ReadFlows(JsonNode? node, string channelKey) =>
        (node as JsonArray ?? []).OfType<JsonObject>().Select(f => new CacheFlow
        {
            Id = Str(f, "id") ?? "",
            ContainerId = Str(f, "container"),
            Title = Str(f, "title"),
            Channel = Str(f, channelKey),
            Writers = ReadClasses(f["writers"]) ?? [],
            Readers = ReadClasses(f["readers"]) ?? [],
        }).ToList();

    // ================================================================== Writing

    /// <summary>The internal models of a configs folder, as `migrate` and `init` hand them to Write.</summary>
    public sealed class Model
    {
        public AppContextDocument? Context { get; init; }
        public CatalogDocument? Catalog { get; init; }
        public ArchitectureDocument? Architecture { get; init; }
        public CodeFlowsDocument? Flows { get; init; }

        /// <summary>Custom views by stem, e.g. "architecture" → appspec.architecture.json.</summary>
        public List<(string Name, DiagramDocument Diagram)> Diagrams { get; init; } = [];
    }

    /// <summary>Writes the model in the readable format. Returns file name → document.</summary>
    public static Dictionary<string, JsonNode> Write(Model model)
    {
        var files = new Dictionary<string, JsonNode>();
        var nodeDetails = new JsonObject();
        var edgeDetails = new JsonObject();
        var nodeTypes = new JsonObject();
        var edgeTypes = new JsonObject();
        var displayNames = model.Context?.DisplayNames ?? [];

        if (model.Context is { } context) files[ConfigFiles.Context] = WriteContext(context);

        if (model.Catalog is { } catalog)
        {
            var conflicts = AddTypes(nodeTypes, edgeTypes, catalog.NodeTypes, catalog.RelationshipTypes);
            var doc = WriteView(catalog.Layers, catalog.Nodes, catalog.Relationships, nodeDetails, edgeDetails, displayNames);
            if (conflicts is not null) doc["styles"] = conflicts;
            files[ConfigFiles.Catalog] = doc;
        }

        if (model.Architecture is { } architecture && architecture.Containers.Count > 0)
        {
            var nodes = new JsonArray();
            foreach (var (containerId, definition) in architecture.Containers)
            {
                foreach (var component in definition.Components)
                {
                    var (label, localName) = Label(component.Name, DisplayText.Humanize(component.Id));
                    nodes.Add(new JsonObject { ["id"] = component.Id, ["label"] = label, ["group"] = containerId });
                    var entry = new JsonObject();
                    if (localName is not null) entry["localName"] = localName;
                    if (component.Description is not null) entry["description"] = component.Description;
                    if (component.Classes is not null) entry["classes"] = WriteClasses(component.Classes);
                    MergeDetails(nodeDetails, component.Id, entry, inlineTarget: null);
                }
            }
            files[ConfigFiles.Architecture] = new JsonObject { ["nodes"] = nodes };
        }

        if (model.Flows is { } flows) files[ConfigFiles.CodeFlows] = WriteCode(flows);

        // Which views use each node kind and edge type. A type defined by a custom view only becomes shared when no
        // other view uses that name; otherwise it stays on the view, exactly where it applied before.
        var c4Kinds = (model.Catalog?.Nodes.Select(n => n.Kind) ?? []).Concat(["component", "container-reference", "software-system", "code", "code-heading"]);
        var c4Vias = (model.Catalog?.Relationships.Select(r => r.Via) ?? []).Concat(["code"]);
        var usage = new List<(string Scope, HashSet<string> Kinds, HashSet<string> Vias)>
        {
            ("c4", c4Kinds.OfType<string>().ToHashSet(), c4Vias.OfType<string>().ToHashSet()),
        };
        usage.AddRange(model.Diagrams.Select(d => (d.Name, d.Diagram.Nodes.Select(n => n.Kind).OfType<string>().ToHashSet(), d.Diagram.Relationships.Select(r => r.Via).OfType<string>().ToHashSet())));

        foreach (var (name, diagram) in model.Diagrams)
        {
            var doc = new JsonObject();
            if (diagram.Label is not null) doc["name"] = diagram.Label;
            if (diagram.Title is not null) doc["title"] = diagram.Title;
            if (diagram.Order is not null) doc["order"] = diagram.Order;
            if (diagram.Focus is not null) doc["focus"] = diagram.Focus;
            foreach (var (key, value) in WriteView(diagram.Layers, diagram.Nodes, diagram.Relationships, nodeDetails, edgeDetails, displayNames))
            {
                doc[key] = value?.DeepClone();
            }
            var others = usage.Where(u => u.Scope != name).ToList();
            // Shared when every other view that uses the name defines it identically (the C4 views use the shared types).
            bool SameNode(string scope, string id, JsonNode definition) => scope == "c4"
                ? JsonNode.DeepEquals(nodeTypes[id], definition)
                : model.Diagrams.First(d => d.Name == scope).Diagram.NodeTypes.TryGetValue(id, out var other) && JsonNode.DeepEquals(Compact(other), definition);
            bool SameEdge(string scope, string id, JsonNode definition) => scope == "c4"
                ? JsonNode.DeepEquals(edgeTypes[id], definition)
                : model.Diagrams.First(d => d.Name == scope).Diagram.RelationshipTypes.TryGetValue(id, out var other) && JsonNode.DeepEquals(Compact(other), definition);
            var sharedNodes = diagram.NodeTypes.Where(t => others.Where(o => o.Kinds.Contains(t.Key)).All(o => SameNode(o.Scope, t.Key, Compact(t.Value)))).ToDictionary();
            var sharedEdges = diagram.RelationshipTypes.Where(t => others.Where(o => o.Vias.Contains(t.Key)).All(o => SameEdge(o.Scope, t.Key, Compact(t.Value)))).ToDictionary();
            var local = AddTypes(nodeTypes, edgeTypes, sharedNodes, sharedEdges) ?? [];
            // A type another view also uses stays local unless it matches the shared definition exactly.
            foreach (var (id, definition) in diagram.NodeTypes.Where(t => !sharedNodes.ContainsKey(t.Key) && !JsonNode.DeepEquals(nodeTypes[t.Key], Compact(t.Value))))
            {
                if (local["nodeTypes"] is not JsonObject bucket) local["nodeTypes"] = bucket = [];
                bucket[id] = Compact(definition);
            }
            foreach (var (id, definition) in diagram.RelationshipTypes.Where(t => !sharedEdges.ContainsKey(t.Key) && !JsonNode.DeepEquals(edgeTypes[t.Key], Compact(t.Value))))
            {
                if (local["edgeTypes"] is not JsonObject bucket) local["edgeTypes"] = bucket = [];
                bucket[id] = Compact(definition);
            }
            if (local.Count > 0) doc["styles"] = local;
            files[$"appspec.{name}.json"] = doc;
        }

        if (nodeDetails.Count > 0) files[ConfigFiles.NodeDetails] = nodeDetails;
        if (edgeDetails.Count > 0) files[ConfigFiles.EdgeDetails] = edgeDetails;
        var styles = new JsonObject();
        if (nodeTypes.Count > 0) styles["nodeTypes"] = nodeTypes;
        if (edgeTypes.Count > 0) styles["edgeTypes"] = edgeTypes;
        if (styles.Count > 0) files[ConfigFiles.Styles] = styles;
        return files;
    }

    private static JsonObject WriteContext(AppContextDocument context)
    {
        var defaults = new AppContextDocument();
        var system = new JsonObject { ["id"] = context.System.Id, ["label"] = context.System.Name };
        if (context.System.Label is { } caption && caption != $"{context.System.Name}\nSoftware System") system["caption"] = caption;
        if (context.System.Description is not null) system["description"] = context.System.Description;
        var doc = new JsonObject { ["title"] = context.Title, ["system"] = system };
        if (context.Sections.Actors != defaults.Sections.Actors || context.Sections.System != defaults.Sections.System || context.Sections.External != defaults.Sections.External)
        {
            doc["sections"] = new JsonObject { ["actors"] = context.Sections.Actors, ["system"] = context.Sections.System, ["external"] = context.Sections.External };
        }
        doc["actors"] = Array(context.ActorLayers);
        doc["external"] = Array(context.ExternalLayers);
        return doc;
    }

    /// <summary>A view: groups, nodes (id, label, type, group), edges (id, source, target, type, label); details go to the shared files.</summary>
    private static JsonObject WriteView(
        List<LayerDefinition> layers, List<CatalogNode> sourceNodes, List<Relationship> relationships,
        JsonObject nodeDetails, JsonObject edgeDetails, Dictionary<string, string> displayNames)
    {
        var doc = new JsonObject();
        if (layers.Count > 0)
        {
            var groups = new JsonObject();
            foreach (var layer in layers.Where(l => !string.IsNullOrEmpty(l.Id)))
            {
                var title = layer.Title ?? DisplayText.Humanize(layer.Id);
                groups[layer.Id] = layer.Style is null || layer.Style == layer.Id
                    ? JsonValue.Create(title)
                    : new JsonObject { ["title"] = title, ["style"] = layer.Style };
            }
            doc["groups"] = groups;
        }

        var nodes = new JsonArray();
        foreach (var source in sourceNodes)
        {
            var node = new JsonObject { ["id"] = source.Id };
            // A node without a name shows its id (or, in a custom view, the name from appspec.containers.json): keep it without a label.
            string? localName = null;
            if (!string.IsNullOrEmpty(source.Name))
            {
                (var label, localName) = Label(source.Name, displayNames.GetValueOrDefault(source.Id) ?? DisplayText.Humanize(source.Id));
                node["label"] = label;
            }
            if (source.Kind is not null) node["type"] = source.Kind;
            if (source.Layer is not null) node["group"] = source.Layer;
            nodes.Add(node);

            var entry = new JsonObject();
            if (localName is not null) entry["localName"] = localName;
            if (source.Description is not null) entry["description"] = source.Description;
            if (source.Status is not null && source.Status != "present") entry["status"] = source.Status;
            if (source.Topic is not null) entry["topic"] = source.Topic;
            if (source.ConsumerGroup is not null) entry["group"] = source.ConsumerGroup;
            if (source.Environments is not null) entry["environments"] = WriteEnvironments(source.Environments);
            MergeDetails(nodeDetails, source.Id, entry, inlineTarget: node);
        }
        doc["nodes"] = nodes;

        var edges = new JsonArray();
        foreach (var relationship in relationships)
        {
            var edge = new JsonObject
            {
                ["id"] = relationship.Id,
                ["source"] = relationship.From,
                ["target"] = relationship.To,
            };
            if (relationship.Via is not null) edge["type"] = relationship.Via;
            if (relationship.Channel is not null) edge["label"] = relationship.Channel;
            edges.Add(edge);

            var entry = new JsonObject();
            if (relationship.Condition is not null) entry["condition"] = relationship.Condition;
            if (relationship.DataModel is not null) entry["dataModel"] = relationship.DataModel;
            if (relationship.Role is not null) entry["role"] = relationship.Role;
            if (relationship.Delivery is not null) entry["delivery"] = relationship.Delivery;
            if (relationship.Details is { } details)
            {
                var clash = details.Count == 0 || details.Keys.Any(k => EdgeCoreKeys.Contains(k) || EdgeDetailKeys.Contains(k));
                if (clash) entry["details"] = new JsonObject(details.Select(p => KeyValuePair.Create(p.Key, (JsonNode?)JsonValue.Create(p.Value))));
                else foreach (var (key, value) in details) entry[key] = value;
            }
            MergeDetails(edgeDetails, relationship.Id, entry, inlineTarget: edge);
        }
        doc["edges"] = edges;
        return doc;
    }

    /// <summary>
    /// Adds a node's or edge's details to the shared file. A value that differs from what another view already
    /// put there is written inline on the node or edge instead, so nothing is lost or changed.
    /// </summary>
    private static void MergeDetails(JsonObject shared, string id, JsonObject entry, JsonObject? inlineTarget)
    {
        if (entry.Count == 0) return;
        if (shared[id] is not JsonObject existing)
        {
            shared[id] = entry;
            return;
        }
        foreach (var (key, value) in entry.ToList())
        {
            if (!existing.ContainsKey(key)) existing[key] = value?.DeepClone();
            else if (!JsonNode.DeepEquals(existing[key], value))
            {
                if (inlineTarget is null) throw new InvalidOperationException($"Conflicting details for {id}.{key}.");
                inlineTarget[key] = value?.DeepClone();
            }
        }
    }

    /// <summary>Adds types to the shared styles; returns the ones that differ from an existing definition (kept on the view).</summary>
    private static JsonObject? AddTypes(JsonObject nodeTypes, JsonObject edgeTypes,
        Dictionary<string, NodeTypeDefinition> nodes, Dictionary<string, RelationshipTypeDefinition> edges)
    {
        JsonObject? conflicts = null;
        void Add(JsonObject target, string key, string id, JsonNode definition)
        {
            if (target[id] is null) target[id] = definition;
            else if (!JsonNode.DeepEquals(target[id], definition))
            {
                conflicts ??= [];
                if (conflicts[key] is not JsonObject bucket) conflicts[key] = bucket = [];
                bucket[id] = definition;
            }
        }
        foreach (var (id, definition) in nodes) Add(nodeTypes, "nodeTypes", id, Compact(definition));
        foreach (var (id, definition) in edges) Add(edgeTypes, "edgeTypes", id, Compact(definition));
        return conflicts;
    }

    private static JsonObject Compact<T>(T value)
    {
        var node = System.Text.Json.JsonSerializer.SerializeToNode(value, CatalogJson.Options)!.AsObject();
        foreach (var key in node.Where(p => p.Value is null).Select(p => p.Key).ToList()) node.Remove(key);
        return node;
    }

    private static JsonObject WriteEnvironments(List<EnvironmentAccess> environments)
    {
        var result = new JsonObject();
        foreach (var environment in environments)
        {
            var id = environment.Id ?? environment.Name ?? $"environment-{result.Count + 1}";
            var entry = new JsonObject();
            if (environment.Name is not null && environment.Name != DisplayText.Humanize(id)) entry["name"] = environment.Name;
            if (environment.Http is not null) entry["http"] = environment.Http;
            if (environment.Grpc is not null) entry["grpc"] = environment.Grpc;
            if (environment.Access is not null) entry["access"] = environment.Access;
            result[id] = entry;
        }
        return result;
    }

    public static JsonObject WriteClasses(IEnumerable<Participant> classes)
    {
        var result = new JsonObject();
        foreach (var participant in classes) result[participant.Name] = Array(participant.Methods ?? []);
        return result;
    }

    private static JsonObject WriteCode(CodeFlowsDocument flows)
    {
        var classes = new JsonObject();
        foreach (var (container, vias) in flows.Sides)
        {
            var byVia = new JsonObject();
            foreach (var (via, roles) in vias)
            {
                var byRole = new JsonObject();
                foreach (var (role, participants) in roles.Where(r => r.Value.Count > 0)) byRole[role] = WriteClasses(participants);
                if (byRole.Count > 0) byVia[via] = byRole;
            }
            if (byVia.Count > 0) classes[container] = byVia;
        }
        JsonArray Flows(List<CacheFlow> list, string channelKey) => new(list.Select(f =>
        {
            var o = new JsonObject { ["id"] = f.Id };
            if (f.ContainerId is not null) o["container"] = f.ContainerId;
            if (f.Title is not null) o["title"] = f.Title;
            if (f.Channel is not null) o[channelKey] = f.Channel;
            o["writers"] = WriteClasses(f.Writers);
            o["readers"] = WriteClasses(f.Readers);
            return (JsonNode?)o;
        }).ToArray());

        var doc = new JsonObject { ["classes"] = classes, ["cache"] = Flows(flows.Redis, "key") };
        var other = new JsonObject();
        if (flows.Kafka.Count > 0) other["kafka"] = Flows(flows.Kafka, "channel");
        if (flows.Sql.Count > 0) other["sql"] = Flows(flows.Sql, "channel");
        if (flows.Http.Count > 0) other["http"] = Flows(flows.Http, "channel");
        if (other.Count > 0) doc["flows"] = other;
        return doc;
    }

    /// <summary>The label people see. A Persian name keeps its original text as localName.</summary>
    private static (string Label, string? LocalName) Label(string? name, string fallback) =>
        string.IsNullOrEmpty(name) ? (fallback, null)
        : DisplayText.IsArabicScript(name) ? (fallback, name)
        : (name, null);

    // ================================================================== Helpers

    public static string? Str(JsonNode? node, string key) =>
        node?[key] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static List<string>? Strings(JsonNode? node) =>
        node is JsonArray array ? array.Select(v => v?.ToString() ?? "").ToList() : null;

    private static JsonArray Array(IEnumerable<string> values) => new(values.Select(v => (JsonNode?)JsonValue.Create(v)).ToArray());
}
