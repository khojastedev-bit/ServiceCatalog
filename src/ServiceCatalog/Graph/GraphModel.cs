using ServiceCatalog.Catalog;

namespace ServiceCatalog.Graph;

public static class Vias
{
    public const string All = "all";
    public static readonly string[] Filters = ["all", "kafka", "sql", "http", "redis"];
    public static readonly string[] CodeOrder = ["redis", "kafka", "sql", "http"];

    public static string FilterLabel(string via) => via switch
    {
        "all" => "All", "kafka" => "Kafka", "sql" => "SQL", "http" => "HTTP", "redis" => "Redis", _ => via,
    };

    public static string CodeLabel(string via) => via switch
    {
        "redis" => "Cache", "kafka" => "Kafka", "sql" => "Database", "http" => "HTTP / gRPC", _ => via,
    };

    public static string TypeLabel(string? via) => via switch
    {
        "kafka" => "Kafka / Event",
        "redis" => "Redis / Cache or Distributed Lock",
        "sql" => "SQL / Database",
        "http" => "HTTP or gRPC",
        "code" => "In-process Code Dependency",
        _ => via ?? "",
    };
}

public sealed class GraphNode
{
    public required string Id { get; init; }
    public string Name { get; set; } = "";
    public string DisplayLabel { get; set; } = "";
    public string Kind { get; init; } = "";
    public string Layer { get; init; } = "";
    public string Status { get; init; } = "present";
    public string? Description { get; init; }
    public string? Parent { get; set; }
    public string? SectionRole { get; init; }
    public bool Reference { get; init; }
    public string? ContainerId { get; init; }
    public string? ContainerName { get; set; }
    public List<string>? Methods { get; init; }
    public string? RoleLabel { get; init; }
    public string? Via { get; init; }
    public List<EnvironmentAccess>? Environments { get; init; }
    public string? Topic { get; init; }
    public string? ConsumerGroup { get; init; }

    /// <summary>The configs file this node is stored in, when it can be edited.</summary>
    public string? SourceFile { get; init; }
    public int Row { get; set; }

    // Layout: center position and size, in diagram coordinates.
    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }

    public bool IsSection => Kind == "section";
    public bool IsHeading => Kind == "code-heading";
    public bool IsSelectable => !IsSection && !IsHeading;
    public double Left => X - Width / 2;
    public double Top => Y - Height / 2;
    public double Right => X + Width / 2;
    public double Bottom => Y + Height / 2;
}

public sealed class GraphEdge
{
    public required string Id { get; init; }
    public required string From { get; init; }
    public required string To { get; init; }
    public string? Via { get; init; }
    public string? Role { get; init; }
    public string? Channel { get; init; }
    public string? Condition { get; init; }
    public string? DataModel { get; init; }
    public string? Delivery { get; init; }
    public Dictionary<string, string?>? Details { get; set; }

    /// <summary>The id of the relationship in appspec.containers.json, when this edge comes from one.</summary>
    public string? ConfigId { get; init; }

    /// <summary>The configs file holding the relationship (appspec.containers.json or a custom diagram file).</summary>
    public string SourceFile { get; init; } = ConfigFiles.Catalog;

    public string RelationshipId => ConfigId ?? Id;
}

public sealed class ViewModel
{
    public required ViewDescriptor View { get; init; }
    public required string Signature { get; init; }
    public required string Title { get; init; }
    public string? ContainerId { get; init; }
    public required List<GraphNode> Nodes { get; init; }
    public required List<GraphEdge> Edges { get; init; }

    /// <summary>Node and relationship types (labels, shapes, colours) known to this view.</summary>
    public TypeSet Types { get; init; } = new();

    /// <summary>"downstream" shows the full outgoing path when an entry node is focused.</summary>
    public string? Focus { get; init; }

    public GraphNode? Node(string? id) => id is null ? null : Nodes.FirstOrDefault(n => n.Id == id);
    public GraphEdge? Edge(string? id) => id is null ? null : Edges.FirstOrDefault(e => e.Id == id);
}

public sealed class GraphState
{
    /// <summary>Id of the active view (see ViewDescriptor); views come from the appspec.*.json files present.</summary>
    public string ViewId { get; set; } = ViewIds.Container;
    public string Via { get; set; } = Vias.All;
    public string? SelectedId { get; set; }
    public string? FocusNodeId { get; set; }
    public string? ContainerId { get; set; }
    public string? ComponentId { get; set; }
}
