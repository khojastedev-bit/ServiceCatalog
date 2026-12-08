using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;
using MudBlazor;
using ServiceCatalog.Catalog;
using ServiceCatalog.Cli;
using ServiceCatalog.Graph;

namespace ServiceCatalog.Components.Pages;

public sealed partial class Catalog : IAsyncDisposable
{
    [Inject] private DocumentLibrary Library { get; set; } = default!;

    /// <summary>?doc=&lt;id&gt; opens that document directly (used by `service-catalog --doc`).</summary>
    [SupplyParameterFromQuery(Name = "doc")] public string? DocQuery { get; set; }
    [Inject] private IJSRuntime JS { get; set; } = default!;

    private readonly GraphState state = new();

    // Documents: configs/ is the default one, each configs/<name>/ another. With more than one, the toolbar lists
    // them first (browsingDocuments) and shows the chosen document's views with a Back button.
    private List<DocumentInfo> documents = [];
    private DocumentInfo? currentDocument;
    private bool browsingDocuments;
    private CatalogStore Store => Library.Store(currentDocument ?? throw new InvalidOperationException("No document with appspec.*.json files was found."));

    private CatalogSnapshot? snapshot;
    private ViewBuilder? builder;
    private ViewModel? model;
    private GraphScene? scene;
    private string? modelKey;
    private int fitVersion;
    private string? statusMessage;
    private bool reloading;

    // Selection derived from state.
    private GraphNode? selectedNode;
    private GraphEdge? selectedEdge;
    private GraphNode? focusNode;
    private List<GraphEdge> focusEdges = [];

    // Editor.
    private EditTarget? editTarget;
    private string? editTargetFor;
    private string? editStatus;
    private (string? Id, string Text)? savedNotice;
    private bool saving;

    // Search.
    private MudTextField<string>? searchField;
    private string query = "";
    private List<SearchItem> searchItems = [];
    private List<SearchItem> searchMatches = [];
    private readonly HashSet<string> searchViews = [];
    private bool searchOpen;
    private bool searchMinimized;

    // Dialog.
    private bool dialogOpen;
    private string dialogTitle = "";
    private DialogOptions dialogOptions = new();
    private List<EnvironmentAccess>? dialogEnvironments;
    private List<ExampleEditor> dialogExamples = [];
    private GraphEdge? dialogEdge;

    // AI prompt modal (paste into a coding agent to fill the document's sample configs).
    private bool promptDialogOpen;
    private string promptDialogTitle = "";
    private string promptText = "";
    private string promptCopyLabel = "Copy prompt";
    private DialogOptions promptDialogOptions = new() { MaxWidth = MaxWidth.Large, FullWidth = true, CloseButton = true, BackdropClick = true, CloseOnEscapeKey = true };

    private IJSObjectReference? module;
    private DotNetObjectReference<Catalog>? self;

    private sealed class ExampleEditor
    {
        public required int Index { get; init; }
        public string? FileName { get; init; }
        public string? Type { get; init; }
        public string Text { get; set; } = "";
        public int Rows { get; init; }
        public string CopyLabel { get; set; } = "Copy JSON";
        public string SaveLabel { get; set; } = "Save JSON";
    }

    protected override void OnInitialized()
    {
        try
        {
            documents = Library.Documents();
            var requested = DocumentDiscovery.Find(documents, DocQuery);
            currentDocument = requested ?? DocumentDiscovery.Find(documents, null);
            browsingDocuments = documents.Count > 1 && (string.IsNullOrWhiteSpace(DocQuery) || requested is null);
            LoadSnapshot();
        }
        catch (Exception error)
        {
            statusMessage = $"Catalog loading failed: {error.Message}";
        }
    }

    // ---------- Documents ----------

    private bool HasDocuments => documents.Count > 1;

    /// <summary>Shows the document's views in the toolbar and draws its default view.</summary>
    private void OpenDocument(DocumentInfo document)
    {
        browsingDocuments = false;
        if (currentDocument?.Dir == document.Dir && snapshot is not null) return;
        currentDocument = document;
        state.ViewId = ViewIds.Container;
        state.Via = Vias.All;
        state.SelectedId = null;
        state.FocusNodeId = null;
        state.ContainerId = null;
        state.ComponentId = null;
        searchViews.Clear();
        savedNotice = null;
        editTargetFor = null;
        model = null;
        try
        {
            LoadSnapshot();
            statusMessage = null;
        }
        catch (Exception error)
        {
            snapshot = null;
            builder = null;
            scene = null;
            statusMessage = $"{document.Title} could not be loaded: {error.Message}";
        }
    }

    private void BackToDocuments()
    {
        browsingDocuments = true;
        searchOpen = false;
        query = "";
        searchMatches = [];
        state.SelectedId = null;
        state.FocusNodeId = null;
        selectedNode = null;
        selectedEdge = null;
        focusNode = null;
        focusEdges = [];
        editTarget = null;
        editTargetFor = null;
        dialogOpen = false;
        promptDialogOpen = false;
    }

    private void OpenAiPrompt(DocumentInfo document)
    {
        try
        {
            promptText = AiPrompt.ForDocument(Library.ConfigDir, document, documents);
            promptDialogTitle = $"AI prompt — {document.Title}";
            promptCopyLabel = "Copy prompt";
            promptDialogOpen = true;
        }
        catch (Exception error)
        {
            statusMessage = $"AI prompt could not be built: {error.Message}";
        }
    }

    private void OpenAiPromptForCurrent()
    {
        if (currentDocument is not null) OpenAiPrompt(currentDocument);
    }

    private async Task CopyAiPrompt()
    {
        if (module is null || string.IsNullOrEmpty(promptText)) return;
        await module.InvokeVoidAsync("copyText", promptText);
        promptCopyLabel = "Copied";
        StateHasChanged();
        await Task.Delay(1200);
        promptCopyLabel = "Copy prompt";
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender) return;
        module = await JS.InvokeAsync<IJSObjectReference>("import", "./js/catalog.js");
        self = DotNetObjectReference.Create(this);
        await module.InvokeVoidAsync("initShortcuts", self);
    }

    // ---------- Model and scene ----------

    private void LoadSnapshot()
    {
        snapshot = Store.Load();
        builder = new ViewBuilder(snapshot);
        searchItems = builder.SearchItems();
        modelKey = null;
        Refresh();
        UpdateSearchResults();
    }

    /// <summary>Rebuilds the view model when the view changed, then recomputes what is drawn and selected.</summary>
    private void Refresh(bool fitWhenRebuilt = true)
    {
        if (builder is null) return;
        // The views come from the files present; fall back when the active one disappeared (e.g. after Reload).
        if (snapshot!.View(state.ViewId) is null) state.ViewId = builder.DefaultViewId();
        var kind = builder.KindOf(state.ViewId);
        if (kind == ViewKind.Component) state.ContainerId = builder.ValidContainer(state.ContainerId);
        var key = $"{builder.SignatureOf(state)}|{(kind == ViewKind.Component ? state.ContainerId : "")}";
        if (key != modelKey || model is null)
        {
            var viewChanged = modelKey is null || modelKey != key;
            model = builder.Build(state);
            modelKey = key;
            if (viewChanged && fitWhenRebuilt) fitVersion++;
        }

        selectedNode = model.Node(state.SelectedId);
        selectedEdge = selectedNode is null ? model.Edge(state.SelectedId) : null;
        if (selectedNode is null && selectedEdge is null) state.SelectedId = null;
        focusNode = model.Node(state.FocusNodeId);
        if (focusNode is null) state.FocusNodeId = null;
        focusEdges = focusNode is null ? [] : GraphScene.FocusEdges(model, focusNode, state.Via);
        // A filter that the new view does not offer falls back to All.
        if (state.Via != Vias.All && FilterTypes().All(t => t.Id != state.Via))
        {
            state.Via = Vias.All;
            focusEdges = focusNode is null ? [] : GraphScene.FocusEdges(model, focusNode, state.Via);
        }
        scene = GraphScene.Create(model, state);

        if (editTargetFor != state.SelectedId)
        {
            editTargetFor = state.SelectedId;
            editTarget = state.SelectedId is null ? null : Editors.For(snapshot!, selectedNode, selectedEdge, model.Types);
            editStatus = savedNotice?.Id == state.SelectedId ? savedNotice?.Text : null;
        }
    }

    private RelationshipStyle TypeOf(string? via) => (model?.Types ?? new TypeSet()).Relationship(via);

    /// <summary>
    /// Filter buttons: the relationship types used in the current view, in definition order. In-process "code"
    /// edges are always shown under All. The Code view keeps its fixed set, because it is rebuilt per filter.
    /// </summary>
    private IEnumerable<RelationshipStyle> FilterTypes()
    {
        if (model is null || builder is null) return [];
        if (builder.KindOf(state.ViewId) == ViewKind.Code) return Vias.CodeOrder.Select(model.Types.Relationship);
        var present = model.Edges.Select(e => e.Via).OfType<string>().Where(v => v != "code").ToHashSet();
        return model.Types.RelationshipOrder.Where(present.Contains)
            .Concat(present.Except(model.Types.RelationshipOrder).Order(StringComparer.Ordinal))
            .Select(model.Types.Relationship);
    }

    private void ChangeView(string viewId)
    {
        state.ViewId = viewId;
        state.SelectedId = null;
        state.FocusNodeId = null;
        Refresh();
    }

    private void ChangeVia(string via)
    {
        state.Via = via;
        if (builder?.KindOf(state.ViewId) == ViewKind.Code)
        {
            state.SelectedId = null;
            state.FocusNodeId = null;
        }
        Refresh();
    }

    private void SelectElement(string? id)
    {
        if (model is null) return;
        if (id is null)
        {
            // Clicking empty space returns to the focused node and its full set of relationships.
            state.SelectedId = state.FocusNodeId;
            Refresh();
            return;
        }

        state.SelectedId = id;
        if (model.Node(id) is { } node)
        {
            if (node.Kind == "more" && node.Id.StartsWith("more-", StringComparison.Ordinal))
            {
                var viewId = "paths-" + node.Id["more-".Length..];
                if (snapshot!.View(viewId) is not null)
                {
                    ChangeView(viewId);
                    return;
                }
            }
            state.FocusNodeId = id;
            if (node.Kind == "service" && snapshot!.Architecture.Containers.ContainsKey(id)) state.ContainerId = id;
            if (node.Kind == "component")
            {
                state.ContainerId = node.ContainerId;
                state.ComponentId = node.Id;
            }
        }
        Refresh();
    }

    private void SelectRelationship(GraphEdge edge)
    {
        state.SelectedId = edge.Id;
        Refresh();
    }

    private async Task ReloadFromDisk()
    {
        reloading = true;
        try
        {
            savedNotice = null;
            editTargetFor = null;
            // Documents may have been added or removed on disk; keep the open one when it still exists.
            documents = Library.Documents();
            currentDocument = documents.FirstOrDefault(d => d.Dir == currentDocument?.Dir) ?? DocumentDiscovery.Find(documents, null);
            if (!HasDocuments) browsingDocuments = false;
            LoadSnapshot();
            statusMessage = null;
        }
        catch (Exception error)
        {
            statusMessage = $"Reload failed: {error.Message}";
        }
        finally
        {
            reloading = false;
        }
        await Task.CompletedTask;
    }

    // ---------- Detail panel ----------

    private string LabelOf(string id)
    {
        var name = snapshot?.Catalog.Nodes.FirstOrDefault(n => n.Id == id)?.Name ?? model?.Node(id)?.Name;
        return name is null ? id : $"{name} ({id})";
    }

    private IEnumerable<(string Key, string Label, string? Value)> DetailFields()
    {
        if (selectedEdge is { } edge)
        {
            var details = edge.Details;
            string? Detail(string key) => details?.GetValueOrDefault(key);
            yield return ("from", "Source", LabelOf(edge.From));
            yield return ("to", "Target", LabelOf(edge.To));
            yield return ("via", "Relationship type", TypeOf(edge.Via).Label);
            yield return ("delivery", "Delivery", edge.Delivery == "sync" ? "Synchronous" : "Asynchronous");
            switch (edge.Via)
            {
                case "kafka":
                    yield return ("topic", "Topic", edge.Channel);
                    yield return ("reason", "Publish reason", edge.Condition);
                    yield return ("triggeringEvent", "Triggering event", Detail("triggeringEvent") ?? edge.DataModel);
                    yield return ("payload", "Payload / data model", Detail("payload") ?? edge.DataModel);
                    yield return ("role", "Source role", edge.Role);
                    break;
                case "redis":
                    yield return ("keys", "Key or key pattern", Detail("keys") ?? edge.Channel);
                    yield return ("cachedValue", "Cached value", Detail("cachedValue") ?? edge.DataModel);
                    yield return ("reason", "Usage reason", Detail("reason") ?? edge.Condition);
                    break;
                case "sql":
                    yield return ("store", "Store", edge.Channel);
                    yield return ("operation", "Access type", edge.Role);
                    yield return ("model", "Stored model", edge.DataModel);
                    yield return ("reason", "Purpose", edge.Condition);
                    break;
                case "http":
                    yield return ("endpoint", "Route / Client Config", edge.Channel);
                    yield return ("reason", "Call condition and purpose", edge.Condition);
                    yield return ("contract", "Request / Response Contract", edge.DataModel);
                    yield return ("role", "Role", edge.Role);
                    break;
                default:
                    yield return ("relation", "Dependency type", edge.Channel);
                    yield return ("reason", "Description", edge.Condition);
                    yield return ("model", "Model", edge.DataModel);
                    break;
            }
            yield break;
        }

        if (selectedNode is not { } node) yield break;
        yield return ("name", "Name", node.Name);
        yield return ("id", "Identifier", node.Id);
        yield return ("layer", "Layer", node.Layer);
        yield return ("kind", "Kind", node.Kind);
        yield return ("description", "Description", node.Description);
        if (node.Topic is not null) yield return ("topic", "Topic", node.Topic);
        if (node.ConsumerGroup is not null) yield return ("group", "Consumer group", node.ConsumerGroup);
        if (Continuation(node.Id, "container") is { } container) yield return ("continuation-container", "Container choice", container);
        if (Continuation(node.Id, "context") is { } context) yield return ("continuation-context", "Context choice", context);
        if (snapshot!.Versions.ServiceHostVersions.TryGetValue(node.Id, out var version)) yield return ("serviceHostVersion", "ServiceHost version", version);
        if (node.RoleLabel is not null) yield return ("roleLabel", "Class role", node.RoleLabel);
        if (node.ContainerId is not null) yield return ("container", "Container", LabelOf(node.ContainerId));
        if (node.Methods is not null) yield return ("methods", "Methods", string.Join(", ", node.Methods.Select(m => $"{m}()")));
    }

    private string? Continuation(string nodeId, string side)
    {
        if (snapshot is null || !snapshot.Raw.TryGetValue(ConfigFiles.NodeDetails, out var document) || document is null) return null;
        if (document[nodeId]?["continuations"]?[side] is not JsonObject choice) return null;
        var label = choice["label"]?.ToString();
        var id = choice["id"]?.ToString();
        if (string.IsNullOrEmpty(label)) return id;
        return string.IsNullOrEmpty(id) ? label : $"{label} ({id})";
    }

    private List<TypeTemplate> TemplatesFor(GraphEdge edge) =>
        snapshot?.Templates.Relationships.GetValueOrDefault(edge.RelationshipId) ?? [];

    private static string TemplateTitle(GraphEdge edge) => edge.Via == "redis" ? "Cached object template" : "Kafka message template";

    // ---------- Editing ----------

    private async Task SaveEdit()
    {
        if (editTarget is null || snapshot is null) return;
        saving = true;
        editStatus = "Saving…";
        try
        {
            var values = editTarget.Fields.ToDictionary(f => f.Key, f => f.Value ?? "");
            // An item may span its view file and a details file; only files that actually changed are written.
            var originals = editTarget.Files.ToDictionary(f => f, f => snapshot.Raw.TryGetValue(f, out var doc) ? doc : new JsonObject());
            var drafts = originals.ToDictionary(p => p.Key, p => p.Value.DeepClone());
            editTarget.Apply(drafts, values);
            var changed = drafts.Where(p => !JsonNode.DeepEquals(p.Value, originals[p.Key])).ToList();
            foreach (var (file, draft) in changed) Store.Save(file, draft);

            if (editTarget.NextId is { } nextId)
            {
                var previous = state.SelectedId;
                var next = nextId(values);
                if (state.SelectedId == previous) state.SelectedId = next;
                if (state.FocusNodeId == previous) state.FocusNodeId = next;
            }
            savedNotice = (state.SelectedId, changed.Count == 0 ? "No changes" : $"Saved to {string.Join(", ", changed.Select(c => c.Key))}");
            editTargetFor = null;
            snapshot = Store.Load();
            builder = new ViewBuilder(snapshot);
            searchItems = builder.SearchItems();
            model = null;
            Refresh(fitWhenRebuilt: false);
            UpdateSearchResults();
        }
        catch (Exception error)
        {
            editStatus = error.Message;
        }
        finally
        {
            saving = false;
        }
        await Task.CompletedTask;
    }

    // ---------- Search ----------

    private string SearchCount
    {
        get
        {
            if (string.IsNullOrWhiteSpace(query)) return "Type to search nodes and relationships";
            var visible = Math.Min(50, searchMatches.Count);
            return $"{visible}{(searchMatches.Count > visible ? $" of {searchMatches.Count}" : "")} results";
        }
    }

    private void QueryChanged(string? value)
    {
        query = value ?? "";
        searchOpen = true;
        searchMinimized = false;
        UpdateSearchResults();
    }

    private void UpdateSearchResults()
    {
        var text = query.Trim();
        if (text.Length == 0)
        {
            searchMatches = [];
            return;
        }
        var views = searchViews.Count > 0 ? searchViews : (snapshot?.Views.Select(v => v.Id) ?? []).ToHashSet();
        searchMatches = searchItems.Where(i => views.Contains(i.ViewId) && i.Text.Contains(text, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    private void ToggleSearchView(string view)
    {
        if (!searchViews.Remove(view)) searchViews.Add(view);
        UpdateSearchResults();
    }

    private async Task SearchKeyDown(KeyboardEventArgs args)
    {
        if (args.Key == "Enter" && searchMatches.Count > 0) SelectSearchResult(searchMatches[0]);
        else if (args.Key == "ArrowDown" && module is not null) await module.InvokeVoidAsync("focusFirst", "#search-results .search-result");
    }

    private void SelectSearchResult(SearchItem item)
    {
        state.ViewId = item.ViewId;
        var kind = builder?.KindOf(item.ViewId);
        if (kind == ViewKind.Component && item.ContainerId is not null) state.ContainerId = item.ContainerId;
        if (kind == ViewKind.Code && state.Via != Vias.All) state.Via = Vias.All;
        if (item.IsRelationship && item.Via is not null && item.Via != "code" && state.Via != Vias.All && state.Via != item.Via) state.Via = Vias.All;

        state.SelectedId = null;
        state.FocusNodeId = null;
        modelKey = null;
        Refresh();
        if (model!.Node(item.Id) is null && model.Edge(item.Id) is null)
        {
            Refresh();
            return;
        }
        if (item.IsRelationship && item.From is not null && model.Node(item.From) is not null) SelectElement(item.From);
        SelectElement(item.Id);
    }

    private async Task OpenSearch(bool focus)
    {
        searchOpen = true;
        searchMinimized = false;
        UpdateSearchResults();
        if (focus && searchField is not null) await searchField.FocusAsync();
    }

    [JSInvokable]
    public async Task OpenSearch()
    {
        await InvokeAsync(async () =>
        {
            await OpenSearch(focus: true);
            StateHasChanged();
        });
    }

    [JSInvokable]
    public async Task HideSearch()
    {
        await InvokeAsync(() =>
        {
            searchOpen = false;
            StateHasChanged();
        });
    }

    // ---------- Dialogs ----------

    private void OpenAllEnvironments(GraphNode node) =>
        ShowEnvironments($"{node.Name} — environments", node.Environments ?? []);

    private void OpenEnvironment(GraphNode node, EnvironmentAccess environment) =>
        ShowEnvironments($"{node.Name} — {environment.Name}", [environment]);

    private void ShowEnvironments(string title, List<EnvironmentAccess> environments)
    {
        dialogTitle = title;
        dialogEnvironments = environments;
        dialogExamples = [];
        dialogOptions = new DialogOptions { MaxWidth = MaxWidth.Small, FullWidth = true, CloseButton = true, BackdropClick = true, CloseOnEscapeKey = true };
        dialogOpen = true;
    }

    private void OpenExamples(GraphEdge edge)
    {
        dialogEdge = edge;
        dialogTitle = edge.Via == "redis" ? "Redis cached JSON examples" : "Kafka message JSON examples";
        dialogEnvironments = null;
        var examples = snapshot?.Examples.Relationships.GetValueOrDefault(edge.RelationshipId) ?? [];
        dialogExamples = examples.Select((example, index) =>
        {
            var json = example.Sample?.ToJsonString(CatalogJson.Options) ?? "null";
            return new ExampleEditor
            {
                Index = index,
                FileName = example.FileName,
                Type = example.Type,
                Text = json,
                Rows = Math.Min(24, Math.Max(8, json.Split('\n').Length)),
            };
        }).ToList();
        dialogOptions = new DialogOptions { MaxWidth = MaxWidth.Medium, FullWidth = true, CloseButton = true, BackdropClick = true, CloseOnEscapeKey = true };
        dialogOpen = true;
    }

    private async Task CopyExample(ExampleEditor example)
    {
        if (module is null) return;
        await module.InvokeVoidAsync("copyText", example.Text);
        example.CopyLabel = "Copied";
        StateHasChanged();
        await Task.Delay(1200);
        example.CopyLabel = "Copy JSON";
    }

    private async Task SaveExample(ExampleEditor example)
    {
        if (snapshot is null || dialogEdge is null) return;
        try
        {
            var sample = JsonNode.Parse(example.Text);
            var draft = snapshot.Raw[ConfigFiles.Examples].DeepClone();
            if (draft["relationships"]?[dialogEdge.RelationshipId]?.AsArray() is not { } stored || example.Index >= stored.Count || stored[example.Index] is not JsonObject target)
            {
                throw new InvalidOperationException("This example is not stored in appspec.examples.json.");
            }
            target["sample"] = sample;
            Store.Save(ConfigFiles.Examples, draft);
            // Examples do not change the diagram; refresh the data without rebuilding the view.
            snapshot = Store.Load();
            builder = new ViewBuilder(snapshot);
            example.SaveLabel = "Saved";
        }
        catch (JsonException)
        {
            example.SaveLabel = "Invalid JSON";
        }
        catch (Exception)
        {
            example.SaveLabel = "Save failed";
        }
        StateHasChanged();
        await Task.Delay(1200);
        example.SaveLabel = "Save JSON";
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (module is not null) await module.DisposeAsync();
        }
        catch (JSDisconnectedException)
        {
        }
        self?.Dispose();
    }
}
