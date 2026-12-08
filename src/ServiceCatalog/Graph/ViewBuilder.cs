using System.Text.RegularExpressions;
using ServiceCatalog.Catalog;

namespace ServiceCatalog.Graph;

/// <summary>Builds the view models (nodes with positions, edges) for the views a configs folder offers.</summary>
public sealed class ViewBuilder(CatalogSnapshot snapshot)
{
    private CatalogDocument Catalog => snapshot.Catalog;
    private ArchitectureDocument Architecture => snapshot.Architecture;
    private CodeFlowsDocument Flows => snapshot.Flows;

    // Types declared in app.containers.json apply to the C4 views; custom views add their own on top.
    private TypeSet ContainerTypes => new((Catalog.NodeTypes, Catalog.RelationshipTypes));

    // Used when a configs folder offers no view at all, so the page can still render.
    private static readonly ViewDescriptor EmptyView = new(ViewIds.Container, ViewKind.Container, ConfigFiles.Catalog, "Container", "No views: add an appspec.*.json file", 0);

    private ViewDescriptor Descriptor(string id) =>
        snapshot.View(id) ?? snapshot.Views.FirstOrDefault(v => v.Kind.ToString().Equals(id, StringComparison.OrdinalIgnoreCase)) ?? EmptyView;

    /// <summary>The view to open first: Container when present, otherwise the first available view.</summary>
    public string DefaultViewId() => (snapshot.View(ViewIds.Container) ?? snapshot.Views.FirstOrDefault() ?? EmptyView).Id;

    public ViewModel Build(GraphState state)
    {
        var view = snapshot.View(state.ViewId) ?? Descriptor(DefaultViewId());
        return view.Kind switch
        {
            ViewKind.Context => BuildContext(view),
            ViewKind.Component => BuildComponent(view, state.ContainerId),
            ViewKind.Code => BuildCode(view, state.Via),
            ViewKind.Diagram => BuildDiagram(view),
            _ => BuildContainer(view),
        };
    }

    public ViewKind KindOf(string? viewId) => (snapshot.View(viewId) ?? EmptyView).Kind;

    public string SignatureOf(GraphState state) => KindOf(state.ViewId) == ViewKind.Code ? $"code|{state.Via}" : state.ViewId;

    public string? ValidContainer(string? containerId) =>
        containerId is not null && Architecture.Containers.ContainsKey(containerId)
            ? containerId
            : Architecture.Containers.Keys.FirstOrDefault();

    // ---------- Container ----------

    // Columns come from the "layers" of the file, in order. Nodes whose layer is not listed go to an "Other" column.
    private const double FirstColumnX = 130;
    private const double ColumnSpacing = 330;

    public ViewModel BuildContainer(ViewDescriptor? view = null) =>
        BuildLayered(view ?? Descriptor(ViewIds.Container), Catalog.Layers, Catalog.Nodes, Catalog.Relationships, ConfigFiles.Catalog, ContainerTypes);

    // ---------- Custom diagrams (appspec.<name>.json) ----------

    public ViewModel BuildDiagram(ViewDescriptor view)
    {
        var diagram = snapshot.Diagrams.GetValueOrDefault(view.File) ?? new DiagramDocument();
        return BuildLayered(view, diagram.Layers, diagram.Nodes, diagram.Relationships, view.File,
            new TypeSet((Catalog.NodeTypes, Catalog.RelationshipTypes), (diagram.NodeTypes, diagram.RelationshipTypes)), diagram.Focus);
    }

    private static ViewModel BuildLayered(ViewDescriptor view, List<LayerDefinition> sourceLayers, List<CatalogNode> sourceNodes, List<Relationship> relationships, string file, TypeSet types, string? focus = null)
    {
        var layers = sourceLayers.Where(l => !string.IsNullOrEmpty(l.Id)).DistinctBy(l => l.Id).ToList();
        var known = layers.Select(l => l.Id).ToHashSet();
        if (sourceNodes.Any(n => !known.Contains(n.Layer ?? ""))) layers.Add(new LayerDefinition { Id = "", Title = "Other" });

        var nodes = new List<GraphNode>();
        var columns = new Dictionary<string, (string Parent, double X)>();
        for (var i = 0; i < layers.Count; i++)
        {
            var layer = layers[i];
            var sectionId = $"section-{(layer.Id.Length > 0 ? layer.Id : "other")}";
            nodes.Add(Section(sectionId, layer.Title ?? DisplayText.Humanize(layer.Id), layer.Style ?? layer.Id));
            columns[layer.Id] = (sectionId, FirstColumnX + i * ColumnSpacing);
        }

        var counters = new Dictionary<string, int>();
        foreach (var source in sourceNodes)
        {
            var layer = known.Contains(source.Layer ?? "") ? source.Layer! : "";
            var column = columns[layer];
            var index = counters.GetValueOrDefault(layer);
            counters[layer] = index + 1;
            nodes.Add(FromCatalog(source, column.Parent, column.X, 100 + index * 105, sourceFile: file, caption: focus == "downstream"));
        }

        return Finish(new ViewModel
        {
            View = view,
            Signature = view.Id,
            Title = view.Title,
            Types = types,
            Focus = focus,
            Nodes = nodes,
            Edges = relationships.Select(r => FromRelationship(r, r.Id, r.From, r.To, configId: r.Id, sourceFile: file)).ToList(),
        });
    }

    // ---------- Context ----------

    public ViewModel BuildContext(ViewDescriptor? view = null)
    {
        // Everything not in an actor or external layer is collapsed into the one software system (appspec.context.json).
        var context = snapshot.Context;
        var system = context.System;
        bool IsActor(CatalogNode node) => context.ActorLayers.Contains(node.Layer ?? "");
        bool IsOutside(CatalogNode node) => IsActor(node) || context.ExternalLayers.Contains(node.Layer ?? "");
        var outside = Catalog.Nodes.Where(IsOutside).ToList();
        var outsideIds = outside.Select(n => n.Id).ToHashSet();
        var systemId = system.Id;

        var nodes = new List<GraphNode>
        {
            Section("context-actors", context.Sections.Actors, "actors"),
            Section("context-system", context.Sections.System, "system"),
            Section("context-external", context.Sections.External, "external"),
            new()
            {
                Id = systemId,
                Name = system.Name,
                DisplayLabel = system.Label ?? $"{system.Name}\nSoftware System",
                Kind = "software-system",
                Layer = "system",
                Parent = "context-system",
                X = 650,
                Y = 280,
                Description = system.Description ?? $"{system.Name}. Internal containers are represented as one software system at Context level.",
            },
        };
        int clients = 0, externals = 0;
        foreach (var node in outside)
        {
            var isClient = IsActor(node);
            var index = isClient ? clients++ : externals++;
            nodes.Add(FromCatalog(node, isClient ? "context-actors" : "context-external", isClient ? 180 : 1120, 100 + index * 115));
        }

        var seen = new HashSet<string>();
        var edges = new List<GraphEdge>();
        foreach (var relationship in Catalog.Relationships)
        {
            var fromOutside = outsideIds.Contains(relationship.From);
            var toOutside = outsideIds.Contains(relationship.To);
            if (!fromOutside && !toOutside) continue;
            var from = fromOutside ? relationship.From : systemId;
            var to = toOutside ? relationship.To : systemId;
            if (from == to || !seen.Add($"{from}|{to}|{relationship.Via}")) continue;
            edges.Add(FromRelationship(relationship, $"context-{edges.Count}", from, to,
                channel: relationship.Via == "http" ? "System API" : relationship.Channel));
        }

        return Finish(new ViewModel
        {
            View = view ?? Descriptor(ViewIds.Context),
            Types = ContainerTypes,
            Signature = ViewIds.Context,
            Title = (view ?? Descriptor(ViewIds.Context)).Title,
            Nodes = nodes,
            Edges = edges,
        });
    }

    // ---------- Component ----------

    public ViewModel BuildComponent(ViewDescriptor? view, string? requestedContainer)
    {
        var containerId = ValidContainer(requestedContainer);
        var nodes = new List<GraphNode>
        {
            Section("component-internal-section", "Internal components", "component"),
            Section("component-dependency-section", "External dependencies", "dependency"),
        };
        var edges = new List<GraphEdge>();
        var containerName = Catalog.Nodes.FirstOrDefault(n => n.Id == containerId)?.Name ?? containerId;

        if (containerId is not null)
        {
            var components = Architecture.Containers[containerId].Components.Select((component, index) => new GraphNode
            {
                Id = component.Id,
                Name = component.Name ?? component.Id,
                DisplayLabel = component.Name ?? component.Id,
                Description = component.Description,
                Kind = "component",
                Layer = "component",
                ContainerId = containerId,
                Parent = "component-internal-section",
                X = 420,
                Y = 100 + index * 120,
            }).ToList();
            nodes.AddRange(components);

            var related = Catalog.Relationships.Where(r => r.From == containerId || r.To == containerId).ToList();
            var referenceIds = related.Select(r => r.From == containerId ? r.To : r.From).Where(id => id != containerId).ToHashSet();
            var referenceIndex = 0;
            foreach (var node in Catalog.Nodes.Where(n => referenceIds.Contains(n.Id)))
            {
                var reference = FromCatalog(node, "component-dependency-section", 980, 100 + referenceIndex++ * 105, kind: "container-reference", reference: true);
                nodes.Add(reference);
            }

            edges.AddRange(InternalComponentRelationships(components));
            for (var index = 0; index < related.Count; index++)
            {
                var relationship = related[index];
                if (relationship.From == containerId && relationship.To == containerId) continue;
                var outgoing = relationship.From == containerId;
                var component = PickComponent(components, relationship.Via, outgoing);
                if (component is null) continue;
                edges.Add(FromRelationship(relationship, $"component-external-{index}",
                    outgoing ? component.Id : relationship.From,
                    outgoing ? relationship.To : component.Id,
                    configId: relationship.Id));
            }
        }

        return Finish(new ViewModel
        {
            View = view ?? Descriptor(ViewIds.Component),
            Types = ContainerTypes,
            Signature = ViewIds.Component,
            Title = $"{(view ?? Descriptor(ViewIds.Component)).Title}: {containerName}",
            ContainerId = containerId,
            Nodes = nodes,
            Edges = edges,
        });
    }

    private static IEnumerable<GraphEdge> InternalComponentRelationships(List<GraphNode> components)
    {
        if (components.Count < 2) yield break;
        var application = components.FirstOrDefault(c => Regex.IsMatch(c.Name, "application|engine", RegexOptions.IgnoreCase)) ?? components[1];
        var index = 0;
        foreach (var item in components.Where(c => c.Id != application.Id))
        {
            var outward = Regex.IsMatch(item.Name, "persistence|cache|acl|client", RegexOptions.IgnoreCase);
            yield return new GraphEdge
            {
                Id = $"component-internal-{index++}",
                From = outward ? application.Id : item.Id,
                To = outward ? item.Id : application.Id,
                Via = "code",
                Role = "calls",
                Channel = "in-process",
                Condition = "Internal component collaboration",
                DataModel = "command / query / domain object",
                Delivery = "sync",
            };
        }
    }

    private static GraphNode? PickComponent(List<GraphNode> components, string? via, bool outgoing)
    {
        var pattern = via switch
        {
            "kafka" => "kafka",
            "redis" => "cache|counter",
            "sql" => "persistence",
            "http" => outgoing ? "client|acl|bank|proxy" : "api|server|ingress|proxy",
            _ => null,
        };
        return (pattern is null ? null : components.FirstOrDefault(c => Regex.IsMatch(c.Name, pattern, RegexOptions.IgnoreCase)))
            ?? components.FirstOrDefault();
    }

    // ---------- Code ----------

    private const double WriterX = 280;
    private const double ReaderX = 860;

    private sealed record Flow(
        string Id, string? Title, string? Channel, string? WriterContainer, string? ReaderContainer,
        List<Participant> Writers, List<Participant> Readers,
        Dictionary<string, string?>? Details = null, string? DataModel = null, string? Role = null);

    public ViewModel BuildCode(ViewDescriptor? view, string via)
    {
        var vias = via == Vias.All ? Vias.CodeOrder : [via];
        var nodes = new List<GraphNode>();
        var edges = new List<GraphEdge>();
        double top = 40;

        foreach (var current in vias)
        {
            var flows = current == "redis" ? CacheFlows() : ChannelFlows(current);
            var (writers, readers, blockEdges) = PlaceParticipants(current, flows);
            if (writers.Count + readers.Count == 0) continue;

            var label = Vias.CodeLabel(current);
            nodes.Add(Heading($"code-writers-{current}", $"{label} writers", WriterX, top));
            nodes.Add(Heading($"code-readers-{current}", $"{label} readers and users", ReaderX, top));
            var columnTop = top + 21 + 30;
            var bottom = Math.Max(Stack(writers, columnTop), Stack(readers, columnTop));
            nodes.AddRange(writers);
            nodes.AddRange(readers);
            edges.AddRange(blockEdges);
            top = bottom + 70;
        }

        if (nodes.Count == 0)
        {
            nodes.Add(new GraphNode
            {
                Id = "code-empty",
                Name = "No registered class",
                DisplayLabel = "No writer or reader is registered for this relationship type.",
                Kind = "code",
                Layer = "code",
                X = 480,
                Y = 180,
                Description = "This filtered code flow is not connected to a known class yet.",
            });
        }

        var viaTitle = via == Vias.All ? "All relationships" : Vias.CodeLabel(via);
        return Finish(new ViewModel
        {
            View = view ?? Descriptor(ViewIds.Code),
            Types = ContainerTypes,
            Signature = $"code|{via}",
            Title = $"{(view ?? Descriptor(ViewIds.Code)).Title}: {viaTitle} — writers and users",
            Nodes = nodes,
            Edges = edges,
        });
    }

    // Code nodes grow with their method list, so the columns are stacked rather than placed on a fixed grid.
    private static double Stack(List<GraphNode> column, double top)
    {
        var y = top;
        foreach (var node in column)
        {
            node.Y = y + node.Height / 2;
            y += node.Height + 22;
        }
        return y;
    }

    private List<Flow> CacheFlows() => Flows.Redis
        .Select(f => new Flow(f.Id, f.Title, f.Channel, f.ContainerId, f.ContainerId, f.Writers, f.Readers))
        .ToList();

    private List<Flow> ChannelFlows(string via) => Catalog.Relationships
        .Where(r => r.Via == via)
        .Select(r =>
        {
            var (writerContainer, readerContainer, writers, readers) = FlowEnds(r, via);
            return new Flow(r.Id, r.Condition, r.Channel, writerContainer, readerContainer, writers, readers, r.Details, r.DataModel, r.Role);
        })
        .Where(f => f.Writers.Count > 0 && f.Readers.Count > 0)
        .ToList();

    private (string? WriterContainer, string? ReaderContainer, List<Participant> Writers, List<Participant> Readers) FlowEnds(Relationship relationship, string via)
    {
        var fromService = IsService(relationship.From);
        var toService = IsService(relationship.To);
        if (via == "sql")
        {
            var owner = fromService ? relationship.From : relationship.To;
            return (owner, owner, ClassList(owner, "sql", "writers"), ClassList(owner, "sql", "readers"));
        }
        if (via == "http" && fromService && !toService)
        {
            return (relationship.From, relationship.From, ClassList(relationship.From, "http", "callers"), ClassList(relationship.From, "http", "acl"));
        }
        var writerKey = via == "http" ? "callers" : "writers";
        var readerKey = via == "http" ? "handlers" : "readers";
        List<Participant> External() => [new Participant { Name = "External party", Methods = [] }];
        return (
            fromService ? relationship.From : relationship.To,
            toService ? relationship.To : relationship.From,
            fromService ? ClassList(relationship.From, via, writerKey) : External(),
            toService ? ClassList(relationship.To, via, readerKey) : External());
    }

    private bool IsService(string id) => Catalog.Nodes.Any(n => n.Id == id && n.Kind == "service");

    private List<Participant> ClassList(string containerId, string via, string key) =>
        Flows.Sides.GetValueOrDefault(containerId)?.GetValueOrDefault(via)?.GetValueOrDefault(key) ?? [];

    private (List<GraphNode> Writers, List<GraphNode> Readers, List<GraphEdge> Edges) PlaceParticipants(string via, List<Flow> flows)
    {
        var writers = new Dictionary<string, GraphNode>();
        var readers = new Dictionary<string, GraphNode>();
        var edges = new Dictionary<string, (GraphEdge Edge, List<string> Channels, List<string> Titles)>();

        foreach (var flow in flows)
        {
            var writerIds = flow.Writers.Select(p => Remember(writers, via, "writer", flow.WriterContainer ?? "", p)).ToList();
            var readerIds = flow.Readers.Select(p => Remember(readers, via, "reader", flow.ReaderContainer ?? "", p)).ToList();
            foreach (var from in writerIds)
            {
                foreach (var to in readerIds)
                {
                    var key = $"{from}|{to}";
                    if (!edges.TryGetValue(key, out var entry))
                    {
                        var details = flow.Details ?? (via == "redis"
                            ? new Dictionary<string, string?> { ["keys"] = flow.Channel, ["cachedValue"] = flow.Title, ["reason"] = flow.Title }
                            : null);
                        entry = (new GraphEdge
                        {
                            Id = $"code-rel-{via}-{edges.Count}",
                            From = from,
                            To = to,
                            Via = via,
                            Role = flow.Role ?? RoleFor(via),
                            DataModel = flow.DataModel ?? flow.Channel,
                            Delivery = via == "kafka" ? "async" : "sync",
                            Details = details,
                        }, [], []);
                        edges[key] = entry;
                    }
                    if (flow.Channel is not null && !entry.Channels.Contains(flow.Channel)) entry.Channels.Add(flow.Channel);
                    if (flow.Title is not null && !entry.Titles.Contains(flow.Title)) entry.Titles.Add(flow.Title);
                }
            }
        }

        string ContainerName(string id) => Catalog.Nodes.FirstOrDefault(n => n.Id == id)?.Name ?? id;
        void Label(GraphNode node, int row)
        {
            node.Row = row;
            node.ContainerName = ContainerName(node.ContainerId ?? "");
            node.DisplayLabel = string.Join("\n",
                new[] { node.RoleLabel, node.Name, node.ContainerName }.Concat(node.Methods!.Select(m => $"{m}()")));
            node.Height = Math.Max(120, 30 + node.DisplayLabel.Split('\n').Length * 15);
        }
        var row = 0;
        foreach (var node in writers.Values) Label(node, row++);
        row = 0;
        foreach (var node in readers.Values) Label(node, row++);

        return (
            writers.Values.ToList(),
            readers.Values.ToList(),
            edges.Values.Select(e => new GraphEdge
            {
                Id = e.Edge.Id,
                From = e.Edge.From,
                To = e.Edge.To,
                Via = e.Edge.Via,
                Role = e.Edge.Role,
                DataModel = e.Edge.DataModel,
                Delivery = e.Edge.Delivery,
                Details = e.Edge.Details,
                Channel = string.Join("\n", e.Channels),
                Condition = string.Join("\n", e.Titles),
            }).ToList());
    }

    private static string Remember(Dictionary<string, GraphNode> bucket, string via, string role, string containerId, Participant participant)
    {
        var id = CodeNodeId(via, role, containerId, participant.Name);
        if (!bucket.ContainsKey(id))
        {
            bucket[id] = new GraphNode
            {
                Id = id,
                Name = participant.Name,
                Kind = "code",
                Layer = "code",
                ContainerId = containerId,
                X = role == "writer" ? WriterX : ReaderX,
                Methods = participant.Methods ?? [],
                RoleLabel = role == "writer" ? "Writer" : "Reader / user",
                Via = via,
                Description = role == "writer" ? $"Writer class in {containerId}" : $"Reader or user class in {containerId}",
            };
        }
        return id;
    }

    public static string CodeNodeId(string via, string role, string containerId, string name) => $"code-{via}-{role}-{containerId}-{name}";

    private static string RoleFor(string via) => via switch
    {
        "redis" => "read-write", "kafka" => "producer", "sql" => "read-write", _ => "calls",
    };

    // ---------- Search ----------

    /// <summary>Search covers only the views this configs folder offers.</summary>
    public List<SearchItem> SearchItems()
    {
        var models = new List<ViewModel>();
        foreach (var view in snapshot.Views)
        {
            switch (view.Kind)
            {
                case ViewKind.Context: models.Add(BuildContext(view)); break;
                case ViewKind.Container: models.Add(BuildContainer(view)); break;
                case ViewKind.Component: models.AddRange(Architecture.Containers.Keys.Select(id => BuildComponent(view, id))); break;
                case ViewKind.Code: models.Add(BuildCode(view, Vias.All)); break;
                case ViewKind.Diagram: models.Add(BuildDiagram(view)); break;
            }
        }
        return models.SelectMany(SearchItem.Of).ToList();
    }

    // ---------- Helpers ----------

    private static GraphNode Section(string id, string name, string role) => new()
    {
        Id = id, Name = name, DisplayLabel = name, Kind = "section", Layer = "section", SectionRole = role,
    };

    private static GraphNode Heading(string id, string name, double x, double top) => new()
    {
        Id = id, Name = name, DisplayLabel = name, Kind = "code-heading", Layer = "code", X = x, Y = top + 21, Description = name,
    };

    private static GraphNode FromCatalog(CatalogNode node, string parent, double x, double y, string? kind = null, bool reference = false, string sourceFile = ConfigFiles.Catalog, bool caption = false)
    {
        var name = node.Name ?? node.Id;
        var nodeKind = kind ?? node.Kind ?? "";
        var c4 = caption ? C4Caption(nodeKind) : null;
        return new()
    {
        SourceFile = sourceFile,
        Id = node.Id,
        Name = name,
        DisplayLabel = c4 is null ? name : $"{name}\n{c4}",
        Kind = nodeKind,
        Layer = node.Layer ?? "",
        Status = node.Status ?? "present",
        Description = node.Description,
        Environments = node.Environments,
        Topic = node.Topic,
        ConsumerGroup = node.ConsumerGroup,
        Reference = reference,
        Parent = parent,
        X = x,
        Y = y,
        Height = c4 is null ? 0 : 92,
    };
    }

    /// <summary>Entry-path nodes after the entry use a C4 container or context caption so the shape reads as that template.</summary>
    private static string? C4Caption(string kind) => kind switch
    {
        "service" or "database" or "cache" or "broker" => "Container",
        "external-system" or "person" => "Context",
        "exception" => "Exception",
        _ => null,
    };

    private static GraphEdge FromRelationship(Relationship r, string id, string from, string to, string? configId = null, string? channel = null, string sourceFile = ConfigFiles.Catalog) => new()
    {
        SourceFile = sourceFile,
        Id = id,
        From = from,
        To = to,
        Via = r.Via,
        Role = r.Role,
        Channel = channel ?? r.Channel,
        Condition = r.Condition,
        DataModel = r.DataModel,
        Delivery = r.Delivery,
        Details = r.Details,
        ConfigId = configId,
    };

    /// <summary>Applies node sizes and wraps each section around its children.</summary>
    private static ViewModel Finish(ViewModel model)
    {
        foreach (var node in model.Nodes.Where(n => !n.IsSection))
        {
            if (node.Width == 0) node.Width = node.Kind switch { "software-system" => 270, "code" or "code-heading" => 280, "more" => 88, _ => 210 };
            if (node.Height == 0) node.Height = node.Kind switch { "software-system" => 120, "code" => 120, "code-heading" => 42, "more" => 26, _ => 74 };
        }
        foreach (var more in model.Nodes.Where(n => n.Kind == "more"))
        {
            var above = model.Nodes.Where(n => n.Parent == more.Parent && n != more && !n.IsSection && n.Y < more.Y).MaxBy(n => n.Y);
            if (above is not null) more.Y = above.Bottom + 16 + more.Height / 2;
        }
        foreach (var section in model.Nodes.Where(n => n.IsSection))
        {
            FitSection(section, model.Nodes.Where(n => n.Parent == section.Id).ToList());
        }
        // Sections without children have nothing to frame.
        model.Nodes.RemoveAll(n => n.IsSection && n.Width == 0);
        return model;
    }

    /// <summary>Wraps a section around the given children, like a compound node.</summary>
    public static void FitSection(GraphNode section, IReadOnlyCollection<GraphNode> children)
    {
        if (children.Count == 0) return;
        const double padding = 34;
        var left = children.Min(n => n.Left) - padding;
        var right = children.Max(n => n.Right) + padding;
        var top = children.Min(n => n.Top) - padding - 16;
        var bottom = children.Max(n => n.Bottom) + padding;
        var width = Math.Max(260, right - left);
        var height = Math.Max(130, bottom - top);
        section.X = (left + right) / 2;
        section.Y = top + height / 2;
        section.Width = width;
        section.Height = height;
    }
}
