using System.Text.RegularExpressions;
using ServiceCatalog.Catalog;

namespace ServiceCatalog.Graph;

public sealed partial record SearchItem(
    bool IsRelationship,
    string ViewId,
    string Id,
    string? ContainerId,
    string? Via,
    string? From,
    string Label,
    string Meta,
    string Text)
{
    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    private static string OneLine(string? value) => Whitespace().Replace(value ?? "", " ").Trim();

    private static string Join(params string?[] parts) => string.Join(" · ", parts.Where(p => !string.IsNullOrEmpty(p)));

    public static IEnumerable<SearchItem> Of(ViewModel model)
    {
        var containerId = model.View.Kind == ViewKind.Component ? model.ContainerId : null;
        var names = model.Nodes.ToDictionary(n => n.Id, n => n.Name);
        foreach (var node in model.Nodes.Where(n => n.IsSelectable && n.Id != "code-empty"))
        {
            yield return new SearchItem(false, model.View.Id, node.Id, containerId, node.Via, null,
                OneLine(node.Name),
                Join(model.View.Title, node.Kind, node.ContainerName),
                OneLine(string.Join(' ', new[] { node.Name, node.Id, node.Description, node.DisplayLabel, node.ContainerName }
                    .Concat(node.Methods ?? []))));
        }
        foreach (var edge in model.Edges)
        {
            var from = names.GetValueOrDefault(edge.From) ?? edge.From;
            var to = names.GetValueOrDefault(edge.To) ?? edge.To;
            yield return new SearchItem(true, model.View.Id, edge.Id, containerId, edge.Via, edge.From,
                OneLine(!string.IsNullOrEmpty(edge.Channel) ? edge.Channel : !string.IsNullOrEmpty(edge.Condition) ? edge.Condition : edge.Id),
                Join(model.View.Title, edge.Via, from, to),
                OneLine(string.Join(' ', edge.Channel, edge.Condition, edge.DataModel, edge.From, edge.To, edge.Via, edge.Role, from, to)));
        }
    }
}
