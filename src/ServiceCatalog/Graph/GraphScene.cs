namespace ServiceCatalog.Graph;

/// <summary>
/// What is drawn for a view and state. No edges are drawn until a node is focused; then only that node,
/// its neighbours through edges matching the filter, their sections, and those edges are shown.
/// A view with focus "downstream" follows outgoing edges from an entry (rest, grpc, consumer) to the end of its path.
/// </summary>
public sealed class GraphScene
{
    public required ViewModel Model { get; init; }
    public required List<GraphNode> VisibleNodes { get; init; }
    public required List<GraphEdge> ActiveEdges { get; init; }
    public required List<RoutedEdge> Routes { get; init; }
    public required (double X, double Y, double Width, double Height) Bounds { get; init; }

    /// <summary>The focused node and its neighbours; the canvas brings them into view when they are off-screen.</summary>
    public (double X, double Y, double Width, double Height)? FocusBounds { get; init; }

    public static GraphScene Create(ViewModel model, GraphState state)
    {
        var focus = model.Node(state.FocusNodeId);
        List<GraphNode> visible;
        List<GraphEdge> active;
        if (focus is null)
        {
            // An entry-path view opens on the entries alone. The path and its exceptions appear after an entry is selected.
            visible = model.Focus == "downstream"
                ? EntryColumns(model.Nodes)
                : model.Nodes;
            active = [];
        }
        else
        {
            active = FocusEdges(model, focus, state.Via);
            var ids = active.SelectMany(e => new[] { e.From, e.To }).Append(focus.Id).ToHashSet();
            var parents = model.Nodes.Where(n => ids.Contains(n.Id) && n.Parent is not null).Select(n => n.Parent!).ToHashSet();
            visible = model.Nodes
                .Where(n => ids.Contains(n.Id) || parents.Contains(n.Id) || n.IsHeading)
                .Select(n => n.IsSection ? ShrunkSection(n, model.Nodes.Where(c => c.Parent == n.Id && ids.Contains(c.Id)).ToList()) : n)
                .ToList();
        }

        var byId = visible.ToDictionary(n => n.Id);
        return new GraphScene
        {
            Model = model,
            VisibleNodes = visible,
            ActiveEdges = active,
            Routes = EdgeRouter.Route(byId, active),
            Bounds = BoundsOf(model.Focus == "downstream" && focus is null ? visible : model.Nodes),
            FocusBounds = focus is null ? null : BoundsOf(visible.Where(n => !n.IsSection && !n.IsHeading).ToList()),
        };
    }

    // A section frames only its visible children, so hidden nodes do not leave empty space.
    private static GraphNode ShrunkSection(GraphNode section, List<GraphNode> children)
    {
        var copy = new GraphNode
        {
            Id = section.Id,
            Name = section.Name,
            DisplayLabel = section.DisplayLabel,
            Kind = section.Kind,
            Layer = section.Layer,
            SectionRole = section.SectionRole,
        };
        ViewBuilder.FitSection(copy, children);
        return copy;
    }

    /// <summary>Entry columns, without the container, context, and exception nodes that a selected entry reveals.</summary>
    private static List<GraphNode> EntryColumns(List<GraphNode> nodes)
    {
        var entries = nodes.Where(n => n.Kind is "rest" or "grpc" or "consumer" or "more").ToList();
        var parents = entries.Select(n => n.Parent).OfType<string>().ToHashSet();
        return nodes.Where(n => entries.Contains(n) || (n.IsSection && parents.Contains(n.Id)) || n.IsHeading).ToList();
    }

    public static List<GraphEdge> ConnectedEdges(ViewModel model, string nodeId, string via) =>
        model.Edges.Where(e => (e.From == nodeId || e.To == nodeId) && (via == Vias.All || e.Via == via)).ToList();

    /// <summary>Edges drawn for a focused node: the outgoing path for an entry on a downstream view, otherwise one hop.</summary>
    public static List<GraphEdge> FocusEdges(ViewModel model, GraphNode focus, string via) =>
        model.Focus == "downstream" && focus.Kind is "rest" or "grpc" or "consumer"
            ? DownstreamEdges(model, focus.Id, via)
            : ConnectedEdges(model, focus.Id, via);

    /// <summary>Outgoing edges reachable from <paramref name="start"/>, stopping when a node is seen again.</summary>
    public static List<GraphEdge> DownstreamEdges(ViewModel model, string start, string via)
    {
        // "raises" is an unconditional possible output, so a relationship filter does not drop it.
        var outgoing = model.Edges.Where(e => via == Vias.All || e.Via == via || e.Via == "raises").ToLookup(e => e.From);
        var result = new List<GraphEdge>();
        var seen = new HashSet<string> { start };
        var queue = new Queue<string>();
        queue.Enqueue(start);
        while (queue.Count > 0)
        {
            foreach (var edge in outgoing[queue.Dequeue()])
            {
                result.Add(edge);
                if (seen.Add(edge.To)) queue.Enqueue(edge.To);
            }
        }
        return result;
    }

    public (double X, double Y)? CenterOf(string? id)
    {
        if (Model.Node(id) is { } node) return (node.X, node.Y);
        return Routes.FirstOrDefault(r => r.Edge.Id == id) is { } route ? (route.MidX, route.MidY) : null;
    }

    private static (double, double, double, double) BoundsOf(List<GraphNode> nodes)
    {
        if (nodes.Count == 0) return (0, 0, 100, 100);
        var left = nodes.Min(n => n.Left);
        var top = nodes.Min(n => n.Top);
        return (left, top, nodes.Max(n => n.Right) - left, nodes.Max(n => n.Bottom) - top);
    }
}
