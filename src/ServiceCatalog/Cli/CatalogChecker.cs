using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ServiceCatalog.Catalog;

namespace ServiceCatalog.Cli;

/// <summary>
/// Validates a configs folder. Structural rules (unique ids, valid references, known types, details that belong
/// to an existing node or edge, no secret-like values) always apply; project-specific rules come from appspec.rules.json.
/// </summary>
public static partial class CatalogChecker
{
    private static readonly HashSet<string> RoleValues = ["producer", "consumer", "read-write", "calls"];
    private static readonly HashSet<string> DeliveryValues = ["sync", "async"];

    [GeneratedRegex(@"://|password\s*[:=]|secret\s*[:=]|\b(?:\d{1,3}\.){3}\d{1,3}\b|:\d{2,5}\b|PRIVATE KEY", RegexOptions.IgnoreCase)]
    private static partial Regex SecretPattern();

    [GeneratedRegex(@"^\d+\.\d+\.\d+$")]
    private static partial Regex SemVer();

    public static int Run(string configDir)
    {
        List<string> errors;
        SpecFormat.Loaded? loaded = null;
        try
        {
            loaded = SpecFormat.Read(configDir);
            errors = Check(configDir, loaded);
        }
        catch (InvalidOperationException error)
        {
            errors = [error.Message];
        }
        if (errors.Count > 0)
        {
            Console.Error.WriteLine(string.Join(Environment.NewLine, errors));
            return 1;
        }
        var views = ViewDiscovery.Discover(configDir, loaded!.Diagrams);
        var nodes = loaded.Catalog.Nodes.Count + loaded.Diagrams.Values.Sum(d => d.Nodes.Count);
        var edges = loaded.Catalog.Relationships.Count + loaded.Diagrams.Values.Sum(d => d.Relationships.Count);
        Console.WriteLine($"catalog ok: {nodes} nodes, {edges} edges in {views.Count} views: {string.Join(", ", views.Select(v => $"{v.Label} ({v.File})"))}");
        return 0;
    }

    public static List<string> Check(string configDir, SpecFormat.Loaded loaded)
    {
        var errors = new List<string>();
        var rules = ConfigFiles.ReadOptional<RulesDocument>(configDir, ConfigFiles.Rules);
        if (File.Exists(Path.Combine(configDir, ConfigFiles.Document)))
        {
            try { CatalogJson.Read<DocumentMetadata>(Path.Combine(configDir, ConfigFiles.Document)); }
            catch (Exception error) { errors.Add($"{ConfigFiles.Document}: {error.Message}"); }
        }
        var context = loaded.Context;
        var catalog = loaded.Catalog;

        var hasVersions = File.Exists(Path.Combine(configDir, ConfigFiles.Versions));
        var versions = ConfigFiles.ReadOptional<VersionsDocument>(configDir, ConfigFiles.Versions);
        if (hasVersions && !SemVer().IsMatch(versions.Version ?? "")) errors.Add($"{ConfigFiles.Versions}: catalog version {versions.Version} must be major.minor.patch");

        var templates = CatalogJson.To<TemplatesDocument>(loaded.Raw[ConfigFiles.Templates]);
        var examples = CatalogJson.To<ExamplesDocument>(loaded.Raw[ConfigFiles.Examples]);
        var types = new TypeSet((catalog.NodeTypes, catalog.RelationshipTypes));
        errors.AddRange(CheckTypeDefinitions(ConfigFiles.Styles, catalog.NodeTypes));

        var groupIds = catalog.Layers.Select(l => l.Id).ToHashSet();
        foreach (var group in context.ActorLayers.Concat(context.ExternalLayers).Where(g => groupIds.Count > 0 && !groupIds.Contains(g)))
        {
            errors.Add($"{ConfigFiles.Context}: group {group} is not declared in {ConfigFiles.Catalog} groups");
        }

        // ---------- appspec.containers.json nodes ----------
        var ids = new HashSet<string>();
        var orderedIds = new List<string>();
        foreach (var node in catalog.Nodes)
        {
            if (string.IsNullOrWhiteSpace(node.Id)) errors.Add($"{ConfigFiles.Catalog}: node without id");
            else if (!ids.Add(node.Id)) errors.Add($"duplicate node {node.Id}");
            else orderedIds.Add(node.Id);
            if (groupIds.Count > 0 && !groupIds.Contains(node.Layer ?? "")) errors.Add($"{node.Id} group {node.Layer} is not declared in groups");
            if (node.Status == "placeholder" && rules.PlaceholderKinds.Count > 0 && !rules.PlaceholderKinds.Contains(node.Kind ?? ""))
            {
                errors.Add($"{node.Id} placeholder must be one of: {string.Join(", ", rules.PlaceholderKinds)}");
            }
            foreach (var name in rules.RequiredEnvironments.GetValueOrDefault(node.Kind ?? "") ?? [])
            {
                var environment = node.Environments?.FirstOrDefault(e => e.Id == name);
                if (string.IsNullOrEmpty(environment?.Http) || string.IsNullOrEmpty(environment.Grpc) || string.IsNullOrEmpty(environment.Access))
                {
                    errors.Add($"{node.Id} missing {name} environment access");
                }
            }
        }
        if (ids.Contains(context.System.Id)) errors.Add($"{ConfigFiles.Context}: system id {context.System.Id} collides with a node id");
        errors.AddRange(rules.RequiredNodes.Where(id => !ids.Contains(id)).Select(id => $"missing node {id}"));

        foreach (var (id, serviceVersion) in versions.ServiceHostVersions)
        {
            var node = catalog.Nodes.FirstOrDefault(n => n.Id == id);
            if (node is null) errors.Add($"{ConfigFiles.Versions}: service {id} is not in the catalog");
            else if (node.Kind != "service") errors.Add($"{ConfigFiles.Versions}: {id} is not a service");
            if (!SemVer().IsMatch(serviceVersion)) errors.Add($"{ConfigFiles.Versions}: {id} version must be major.minor.patch");
        }

        // ---------- appspec.containers.json edges ----------
        var edgeIds = new Dictionary<string, string>();
        foreach (var edge in catalog.Relationships)
        {
            var id = edge.Id;
            if (!edgeIds.TryAdd(id, ConfigFiles.Catalog)) errors.Add($"duplicate edge {id}");
            foreach (var field in rules.RequiredRelationshipFields)
            {
                if (string.IsNullOrWhiteSpace(EdgeField(edge, field))) errors.Add($"{(id.Length > 0 ? id : "(no id)")} missing {field}");
            }
            if (!string.IsNullOrEmpty(edge.Via) && !types.IsKnownRelationship(edge.Via)) errors.Add($"{id} unknown edge type {edge.Via} (declare it in {ConfigFiles.Styles} edgeTypes)");
            if (!string.IsNullOrEmpty(edge.Role) && !RoleValues.Contains(edge.Role)) errors.Add($"{id} invalid role {edge.Role}");
            if (!string.IsNullOrEmpty(edge.Delivery) && !DeliveryValues.Contains(edge.Delivery)) errors.Add($"{id} invalid delivery {edge.Delivery}");
            if (!ids.Contains(edge.From)) errors.Add($"{id} unknown source {edge.From}");
            if (!ids.Contains(edge.To)) errors.Add($"{id} unknown target {edge.To}");
            foreach (var field in rules.RequiredDetails.GetValueOrDefault(edge.Via ?? "") ?? [])
            {
                if (string.IsNullOrEmpty(edge.Details?.GetValueOrDefault(field))) errors.Add($"{id} missing {edge.Via} detail {field}");
            }
            if (rules.RequireTemplatesFor.Contains(edge.Via ?? ""))
            {
                if (templates.Relationships.GetValueOrDefault(id) is not { Count: > 0 }) errors.Add($"{id} missing object template");
                var edgeExamples = examples.Relationships.GetValueOrDefault(id) ?? [];
                if (edgeExamples.Count == 0 || edgeExamples.Any(e => string.IsNullOrEmpty(e.FileName) || e.Sample is null)) errors.Add($"{id} missing editable JSON example");
            }
        }

        bool Used(string nodeId) => catalog.Relationships.Any(r => r.From == nodeId || r.To == nodeId);
        errors.AddRange(rules.NodesWithoutEdges.Where(Used).Select(id => $"{id} must stay without edges"));
        var isolatedAllowed = rules.NodesWithoutEdges.Concat(rules.AllowIsolated).ToHashSet();
        errors.AddRange(orderedIds.Where(id => !isolatedAllowed.Contains(id) && !Used(id)).Select(id => $"{id} has no relationship"));
        foreach (var (via, broker) in rules.Brokers)
        {
            if (catalog.Relationships.Any(r => r.Via == via && (r.From == broker || r.To == broker))) errors.Add($"{via} edges must connect services, not the broker node {broker}");
        }

        // ---------- custom views ----------
        foreach (var (file, diagram) in loaded.Diagrams)
        {
            var diagramTypes = new TypeSet((catalog.NodeTypes, catalog.RelationshipTypes), (diagram.NodeTypes, diagram.RelationshipTypes));
            errors.AddRange(CheckTypeDefinitions(file, diagram.NodeTypes));
            var diagramGroups = diagram.Layers.Select(l => l.Id).ToHashSet();
            var diagramIds = new HashSet<string>();
            foreach (var node in diagram.Nodes)
            {
                if (string.IsNullOrWhiteSpace(node.Id)) errors.Add($"{file}: node without id");
                else if (!diagramIds.Add(node.Id)) errors.Add($"{file}: duplicate node {node.Id}");
                if (diagramGroups.Count > 0 && !diagramGroups.Contains(node.Layer ?? "")) errors.Add($"{file}: {node.Id} group {node.Layer} is not declared in groups");
            }
            foreach (var edge in diagram.Relationships)
            {
                if (!edgeIds.TryAdd(edge.Id, file)) errors.Add($"{file}: edge id {edge.Id} is also used in {edgeIds[edge.Id]} (edge ids are shared with {ConfigFiles.EdgeDetails})");
                if (!diagramIds.Contains(edge.From)) errors.Add($"{file}: {edge.Id} unknown source {edge.From}");
                if (!diagramIds.Contains(edge.To)) errors.Add($"{file}: {edge.Id} unknown target {edge.To}");
                if (!string.IsNullOrEmpty(edge.Via) && !diagramTypes.IsKnownRelationship(edge.Via)) errors.Add($"{file}: {edge.Id} unknown edge type {edge.Via} (declare it in {ConfigFiles.Styles} edgeTypes)");
            }
        }

        // ---------- details must belong to something ----------
        var knownNodes = catalog.Nodes.Select(n => n.Id)
            .Concat(loaded.Architecture.Containers.Values.SelectMany(c => c.Components).Select(c => c.Id))
            .Concat(loaded.Diagrams.Values.SelectMany(d => d.Nodes).Select(n => n.Id))
            .ToHashSet();
        foreach (var (id, _) in loaded.Raw[ConfigFiles.NodeDetails] as JsonObject ?? [])
        {
            if (!knownNodes.Contains(id)) errors.Add($"{ConfigFiles.NodeDetails}: {id} is not a node in any view");
        }
        foreach (var (id, _) in loaded.Raw[ConfigFiles.EdgeDetails] as JsonObject ?? [])
        {
            if (!edgeIds.ContainsKey(id)) errors.Add($"{ConfigFiles.EdgeDetails}: {id} is not an edge in any view");
        }

        // ---------- no secrets in what people edit ----------
        var scanned = new[] { ConfigFiles.Catalog, ConfigFiles.NodeDetails, ConfigFiles.EdgeDetails }.Concat(loaded.Diagrams.Keys);
        foreach (var file in scanned.Distinct())
        {
            foreach (var value in Strings(loaded.Raw.GetValueOrDefault(file)))
            {
                if (SecretPattern().IsMatch(value)) errors.Add($"{file}: secret-like value: {(value.Length > 80 ? value[..80] : value)}");
            }
        }
        return errors;
    }

    /// <summary>An edge field by the name used in the files (and in requiredRelationshipFields).</summary>
    private static string? EdgeField(Relationship edge, string field) => SpecFormat.RenamedEdgeFields.GetValueOrDefault(field, field) switch
    {
        "id" => edge.Id,
        "source" => edge.From,
        "target" => edge.To,
        "type" => edge.Via,
        "label" => edge.Channel,
        "condition" => edge.Condition,
        "dataModel" => edge.DataModel,
        "role" => edge.Role,
        "delivery" => edge.Delivery,
        var other => edge.Details?.GetValueOrDefault(other),
    };

    private static IEnumerable<string> CheckTypeDefinitions(string file, Dictionary<string, NodeTypeDefinition> nodeTypes) =>
        nodeTypes.Where(t => t.Value.Shape is not null && !TypeSet.Shapes.Contains(t.Value.Shape))
            .Select(t => $"{file}: node type {t.Key} has unknown shape {t.Value.Shape} (use {string.Join(", ", TypeSet.Shapes)})");

    private static IEnumerable<string> Strings(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var (_, child) in obj) foreach (var value in Strings(child)) yield return value;
                break;
            case JsonArray array:
                foreach (var child in array) foreach (var value in Strings(child)) yield return value;
                break;
            case JsonValue leaf when leaf.TryGetValue<string>(out var text):
                yield return text;
                break;
        }
    }
}
