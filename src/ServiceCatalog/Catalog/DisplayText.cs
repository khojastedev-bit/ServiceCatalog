using System.Text.RegularExpressions;

namespace ServiceCatalog.Catalog;

/// <summary>
/// The diagram is English-only: values written in Persian are shown with a generated English fallback.
/// Only the display models change; the files keep their original text.
/// </summary>
public static partial class DisplayText
{
    [GeneratedRegex(@"[؀-ۿ]")]
    private static partial Regex ArabicScript();

    [GeneratedRegex(@"[._-]+")]
    private static partial Regex Separators();

    [GeneratedRegex(@"\b\w")]
    private static partial Regex WordStart();

    public static bool IsArabicScript(string? value) => value is not null && ArabicScript().IsMatch(value);

    public static string Humanize(string value) =>
        WordStart().Replace(Separators().Replace(value, " "), m => m.Value.ToUpperInvariant());

    public static string RelationshipTypeName(string? via) => via switch
    {
        "kafka" => "Kafka event",
        "redis" => "cache or distributed lock",
        "sql" => "SQL persistence",
        "http" => "HTTP or gRPC call",
        _ => Humanize(via ?? ""),
    };

    private static string? Visible(string? value, string fallback) =>
        string.IsNullOrEmpty(value) ? value : IsArabicScript(value) ? fallback : value;

    public static void Normalize(AppContextDocument context, CatalogDocument catalog, ArchitectureDocument architecture, CodeFlowsDocument flows)
    {
        foreach (var node in catalog.Nodes)
        {
            node.Name = Visible(node.Name, context.DisplayNames.GetValueOrDefault(node.Id) ?? Humanize(node.Id));
            node.Description = Visible(node.Description, $"{node.Name} {node.Kind ?? node.Layer} node.");
        }

        string NodeName(string id) => catalog.Nodes.FirstOrDefault(n => n.Id == id)?.Name ?? Humanize(id);

        foreach (var relationship in catalog.Relationships)
        {
            var type = RelationshipTypeName(relationship.Via);
            relationship.Channel = Visible(relationship.Channel, $"{type} channel");
            relationship.Condition = Visible(relationship.Condition,
                $"{type} interaction from {NodeName(relationship.From)} to {NodeName(relationship.To)}.");
            relationship.DataModel = Visible(relationship.DataModel, $"{type} request, event, or stored model");
            if (relationship.Details is { } details)
            {
                details["keys"] = Visible(details.GetValueOrDefault("keys"), relationship.Channel ?? "");
                details["cachedValue"] = Visible(details.GetValueOrDefault("cachedValue"),
                    relationship.Via == "redis" ? "Cached application data, counter, or distributed-lock metadata." : relationship.DataModel ?? "");
                details["reason"] = Visible(details.GetValueOrDefault("reason"), relationship.Condition ?? "");
                details["triggeringEvent"] = Visible(details.GetValueOrDefault("triggeringEvent"), relationship.DataModel ?? "");
                details["payload"] = Visible(details.GetValueOrDefault("payload"), relationship.DataModel ?? "");
            }
        }

        foreach (var component in architecture.Containers.Values.SelectMany(c => c.Components))
        {
            component.Name = Visible(component.Name, Humanize(component.Id));
            component.Description = Visible(component.Description, $"{component.Name} component.");
        }

        foreach (var flow in flows.Redis.Concat(flows.Kafka).Concat(flows.Sql).Concat(flows.Http))
        {
            flow.Title = Visible(flow.Title, Humanize(flow.Id));
        }
    }

    /// <summary>
    /// Custom diagram nodes may refer to container nodes by id and leave out name, description, or kind;
    /// those are taken from appspec.containers.json, then display rules apply as for containers.
    /// </summary>
    public static void NormalizeDiagram(AppContextDocument context, CatalogDocument catalog, DiagramDocument diagram)
    {
        foreach (var node in diagram.Nodes)
        {
            var shared = catalog.Nodes.FirstOrDefault(n => n.Id == node.Id);
            node.Name ??= shared?.Name;
            node.Description ??= shared?.Description;
            node.Kind ??= shared?.Kind;
            node.Environments ??= shared?.Environments;
            node.Name = Visible(node.Name, context.DisplayNames.GetValueOrDefault(node.Id) ?? Humanize(node.Id)) ?? Humanize(node.Id);
            node.Description = Visible(node.Description, $"{node.Name} {node.Kind ?? node.Layer} node.");
        }
        foreach (var relationship in diagram.Relationships)
        {
            relationship.Channel = Visible(relationship.Channel, RelationshipTypeName(relationship.Via));
            relationship.Condition = Visible(relationship.Condition, $"{RelationshipTypeName(relationship.Via)} relationship.");
            relationship.DataModel = Visible(relationship.DataModel, "");
        }
    }
}
