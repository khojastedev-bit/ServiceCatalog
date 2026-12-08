namespace ServiceCatalog.Catalog;

/// <summary>
/// "nodeTypes" entry, keyed by a node's <c>kind</c>: how nodes of that kind are drawn.
/// <code>"nodeTypes": { "database": { "label": "Database", "shape": "cylinder", "fill": "#eef6ff", "stroke": "#2563eb" } }</code>
/// </summary>
public sealed class NodeTypeDefinition
{
    public string? Label { get; set; }

    /// <summary>box (default), rounded, cylinder, person, ellipse, hexagon.</summary>
    public string? Shape { get; set; }
    public string? Fill { get; set; }
    public string? Stroke { get; set; }
}

/// <summary>
/// "relationshipTypes" entry, keyed by a relationship's <c>via</c>: its name, filter button, colour, and line.
/// <code>"relationshipTypes": { "publishes": { "label": "Publishes event", "short": "Publish", "color": "#f97316", "line": "dashed" } }</code>
/// </summary>
public sealed class RelationshipTypeDefinition
{
    /// <summary>Name shown in the detail panel and relationship list.</summary>
    public string? Label { get; set; }

    /// <summary>Text of the filter button.</summary>
    public string? Short { get; set; }
    public string? Color { get; set; }

    /// <summary>dotted (default), dashed, or solid.</summary>
    public string? Line { get; set; }
}

public sealed record NodeStyle(string Id, string Label, string Shape, string Fill, string Stroke);

public sealed record RelationshipStyle(string Id, string Label, string Short, string Color, string Line)
{
    /// <summary>SVG stroke-dasharray for the line style.</summary>
    public string? DashArray => Line switch { "solid" => null, "dashed" => "7 5", _ => "1 5" };
}

/// <summary>
/// The types a view knows: the built-in ones, overridden and extended by app.containers' definitions,
/// then by the view file's own definitions (for custom views).
/// </summary>
public sealed class TypeSet
{
    public static readonly string[] Shapes = ["box", "rounded", "cylinder", "person", "ellipse", "hexagon"];
    private const string DefaultColor = "#4b5563";

    private static readonly Dictionary<string, RelationshipTypeDefinition> BuiltInRelationships = new()
    {
        ["kafka"] = new() { Label = "Kafka / Event", Short = "Kafka", Color = "#f97316" },
        ["sql"] = new() { Label = "SQL / Database", Short = "SQL", Color = "#2563eb" },
        ["http"] = new() { Label = "HTTP or gRPC", Short = "HTTP", Color = "#059669" },
        ["redis"] = new() { Label = "Redis / Cache or Distributed Lock", Short = "Redis", Color = "#dc2626" },
        ["code"] = new() { Label = "In-process Code Dependency", Short = "Code", Color = DefaultColor },
    };

    private static readonly Dictionary<string, NodeTypeDefinition> BuiltInNodes = new()
    {
        ["database"] = new() { Label = "Database", Shape = "cylinder" },
        ["person"] = new() { Label = "Person", Shape = "person" },
    };

    public static IReadOnlySet<string> BuiltInRelationshipIds { get; } = BuiltInRelationships.Keys.ToHashSet();

    private readonly Dictionary<string, RelationshipStyle> relationships = [];
    private readonly Dictionary<string, NodeStyle> nodes = [];

    /// <summary>Relationship type ids in definition order: built-ins first, then declared ones.</summary>
    public IReadOnlyList<string> RelationshipOrder { get; }

    public IReadOnlyDictionary<string, RelationshipStyle> Relationships => relationships;

    public TypeSet(params (Dictionary<string, NodeTypeDefinition>? Nodes, Dictionary<string, RelationshipTypeDefinition>? Relationships)[] layers)
    {
        var order = BuiltInRelationships.Keys.ToList();
        var mergedRelationships = BuiltInRelationships.ToDictionary(p => p.Key, p => Copy(p.Value));
        var mergedNodes = BuiltInNodes.ToDictionary(p => p.Key, p => Copy(p.Value));
        foreach (var (nodeTypes, relationshipTypes) in layers)
        {
            foreach (var (id, definition) in relationshipTypes ?? [])
            {
                if (!mergedRelationships.TryGetValue(id, out var merged)) { mergedRelationships[id] = merged = new(); order.Add(id); }
                merged.Label = definition.Label ?? merged.Label;
                merged.Short = definition.Short ?? merged.Short;
                merged.Color = definition.Color ?? merged.Color;
                merged.Line = definition.Line ?? merged.Line;
            }
            foreach (var (id, definition) in nodeTypes ?? [])
            {
                if (!mergedNodes.TryGetValue(id, out var merged)) mergedNodes[id] = merged = new();
                merged.Label = definition.Label ?? merged.Label;
                merged.Shape = definition.Shape ?? merged.Shape;
                merged.Fill = definition.Fill ?? merged.Fill;
                merged.Stroke = definition.Stroke ?? merged.Stroke;
            }
        }
        foreach (var (id, d) in mergedRelationships)
        {
            var label = d.Label ?? DisplayText.Humanize(id);
            relationships[id] = new RelationshipStyle(id, label, d.Short ?? label, d.Color ?? DefaultColor, d.Line ?? "dotted");
        }
        foreach (var (id, d) in mergedNodes)
        {
            nodes[id] = new NodeStyle(id, d.Label ?? DisplayText.Humanize(id), Shapes.Contains(d.Shape) ? d.Shape! : "box", d.Fill ?? "#ffffff", d.Stroke ?? "#39424e");
        }
        RelationshipOrder = order;
    }

    public bool IsKnownRelationship(string? via) => via is not null && relationships.ContainsKey(via);

    public RelationshipStyle Relationship(string? via) =>
        via is not null && relationships.TryGetValue(via, out var style)
            ? style
            : new RelationshipStyle(via ?? "", DisplayText.Humanize(via ?? "relationship"), DisplayText.Humanize(via ?? "relationship"), DefaultColor, "dotted");

    public NodeStyle Node(string? kind) =>
        kind is not null && nodes.TryGetValue(kind, out var style) ? style : new NodeStyle(kind ?? "", DisplayText.Humanize(kind ?? "node"), "box", "#ffffff", "#39424e");

    private static RelationshipTypeDefinition Copy(RelationshipTypeDefinition d) => new() { Label = d.Label, Short = d.Short, Color = d.Color, Line = d.Line };

    private static NodeTypeDefinition Copy(NodeTypeDefinition d) => new() { Label = d.Label, Shape = d.Shape, Fill = d.Fill, Stroke = d.Stroke };
}
