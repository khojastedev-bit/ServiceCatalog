using System.Text.Json.Nodes;

namespace ServiceCatalog.Catalog;

public enum ViewKind { Context, Container, Component, Code, Diagram }

/// <summary>A toolbar view, discovered from an appspec.*.json file in configs/.</summary>
public sealed record ViewDescriptor(string Id, ViewKind Kind, string File, string Label, string Title, int Order);

public static class ViewIds
{
    public const string Context = "context";
    public const string Container = "container";
    public const string Component = "component";
    public const string Code = "code";
}

/// <summary>
/// A custom facet: any appspec.&lt;name&gt;.json that is not a built-in facet or a data file becomes its own view.
/// It uses the same shape as appspec.containers.json (layers → columns, nodes, relationships) plus labels.
/// </summary>
public sealed class DiagramDocument
{
    /// <summary>Toolbar button text. Default: the humanized file name, e.g. appspec.architecture.json → "Architecture".</summary>
    public string? Label { get; set; }

    /// <summary>Heading shown above the detail panel. Default: the label.</summary>
    public string? Title { get; set; }

    /// <summary>Position among the toolbar buttons; built-in views use 10–40. Default 100.</summary>
    public int? Order { get; set; }

    /// <summary>How a focused node is expanded. "downstream" follows outgoing edges to the end of the path.</summary>
    public string? Focus { get; set; }

    public List<LayerDefinition> Layers { get; set; } = [];

    /// <summary>Styles per node kind (see TypeSet).</summary>
    public Dictionary<string, NodeTypeDefinition> NodeTypes { get; set; } = [];

    /// <summary>Relationship types per via: label, filter text, colour, line (see TypeSet).</summary>
    public Dictionary<string, RelationshipTypeDefinition> RelationshipTypes { get; set; } = [];
    public List<CatalogNode> Nodes { get; set; } = [];
    public List<Relationship> Relationships { get; set; } = [];
}

/// <summary>Finds which views a configs folder offers: a view exists only when its file exists.</summary>
public static class ViewDiscovery
{
    // Built-in C4 facets and the file that switches each one on.
    private static readonly (string Id, ViewKind Kind, string File, string Label, string Title, int Order)[] BuiltIn =
    [
        (ViewIds.Context, ViewKind.Context, ConfigFiles.Context, "Context", "System Context", 10),
        (ViewIds.Container, ViewKind.Container, ConfigFiles.Catalog, "Container", "Container", 20),
        (ViewIds.Component, ViewKind.Component, ConfigFiles.Architecture, "Component", "Component", 30),
        (ViewIds.Code, ViewKind.Code, ConfigFiles.CodeFlows, "Code", "Code", 40),
    ];

    /// <summary>Files that hold data or settings, never a view of their own.</summary>
    public static readonly IReadOnlySet<string> DataFiles = new HashSet<string>
    {
        ConfigFiles.Templates, ConfigFiles.Examples, ConfigFiles.Versions, ConfigFiles.Rules, ConfigFiles.Sources,
        ConfigFiles.NodeDetails, ConfigFiles.EdgeDetails, ConfigFiles.Styles, ConfigFiles.Document,
    };

    private static readonly HashSet<string> BuiltInFiles = BuiltIn.Select(b => b.File).ToHashSet();

    /// <summary>All appspec.*.json files in the folder.</summary>
    public static IEnumerable<string> FacetFiles(string configDir) =>
        Directory.Exists(configDir)
            ? Directory.EnumerateFiles(configDir, "appspec.*.json").Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal)
            : [];

    /// <summary>Custom diagram files: every appspec.*.json that is neither a built-in facet nor a data file.</summary>
    public static IEnumerable<string> DiagramFiles(string configDir) =>
        FacetFiles(configDir).Where(f => !BuiltInFiles.Contains(f) && !DataFiles.Contains(f));

    public static bool IsConfigsFolder(string dir) => FacetFiles(dir).Any();

    /// <summary>The view id of a custom diagram file: appspec.architecture.json → "architecture".</summary>
    public static string DiagramId(string file) => file["appspec.".Length..^".json".Length];

    public static List<ViewDescriptor> Discover(string configDir, IReadOnlyDictionary<string, DiagramDocument> diagrams)
    {
        // A context file that lists its own nodes is drawn as given instead of being derived from the containers.
        var contextIsDiagram = diagrams.ContainsKey(ConfigFiles.Context);
        var views = BuiltIn
            .Where(b => File.Exists(Path.Combine(configDir, b.File)) && !(contextIsDiagram && b.Kind == ViewKind.Context))
            .Select(b => new ViewDescriptor(b.Id, b.Kind, b.File, b.Label, b.Title, b.Order))
            .ToList();
        foreach (var (file, diagram) in diagrams)
        {
            var id = DiagramId(file);
            var isContext = file == ConfigFiles.Context;
            // appspec.container.json must not shadow the built-in Container view (appspec.containers.json).
            if (!isContext && BuiltIn.Any(b => b.Id == id)) id = $"{id}-view";
            var label = diagram.Label ?? (isContext ? "Context" : DisplayText.Humanize(id));
            views.Add(new ViewDescriptor(id, ViewKind.Diagram, file, label, diagram.Title ?? (isContext ? "System Context" : label), diagram.Order ?? (isContext ? 10 : 100)));
        }
        return views.OrderBy(v => v.Order).ThenBy(v => v.Label, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static JsonNode ReadDiagram(string configDir, string file) => CatalogJson.ReadNode(Path.Combine(configDir, file));
}
