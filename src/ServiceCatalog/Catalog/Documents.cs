using System.Text.Json.Nodes;

namespace ServiceCatalog.Catalog;

/// <summary>
/// One documentation set of a project, e.g. its C4 model or its deployment diagram. A configs/ folder holds one or more:
/// <code>
/// configs/
/// ├── appspec.*.json               the default document (the layout every project had before documents existed)
/// ├── deployment/appspec.*.json    another document, id "deployment"
/// └── events/appspec.*.json        another document, id "events"
/// </code>
/// Each document folder is a complete configs folder of its own (views, node-details, edge-details, styles, rules, ...),
/// plus an optional appspec.document.json with its title, description, and order in the document list.
/// </summary>
public sealed record DocumentInfo(string Id, string Dir, string Title, string? Description, int Order, bool IsDefault)
{
    /// <summary>The folder relative to configs/: "" for the root document, otherwise the subfolder name.</summary>
    public string Folder { get; init; } = "";
}

/// <summary>appspec.document.json: how a document is listed. Every field is optional.</summary>
public sealed class DocumentMetadata
{
    /// <summary>Name in the document list (and Back label). Set this in appspec.document.json; do not reuse the context page heading.</summary>
    public string? Title { get; set; }

    /// <summary>Tooltip and second line in the document list.</summary>
    public string? Description { get; set; }

    /// <summary>Position in the document list (ascending). Default: 0 for the root document, 100 for the others.</summary>
    public int? Order { get; set; }

    /// <summary>The diagram type(s) `init` created the document from, e.g. ["deployment"]; used to tailor the AI prompt.</summary>
    public List<string>? Types { get; set; }
}

public static class DocumentDiscovery
{
    public const string DefaultId = "default";

    /// <summary>Subfolders that never hold a document: backups, the static overview, and hidden folders.</summary>
    private static bool IsIgnoredFolder(string name) =>
        name.StartsWith('.') || name.StartsWith('_') || name.Equals("ArchitectureOverview", StringComparison.OrdinalIgnoreCase);

    /// <summary>A folder that holds appspec.*.json files itself or in a document subfolder.</summary>
    public static bool HasDocuments(string dir) => ViewDiscovery.IsConfigsFolder(dir) || DocumentFolders(dir).Any();

    /// <summary>Subfolders of configs/ that hold appspec.*.json files, ordered by name.</summary>
    public static IEnumerable<string> DocumentFolders(string configDir) =>
        Directory.Exists(configDir)
            ? Directory.EnumerateDirectories(configDir)
                .Where(d => !IsIgnoredFolder(Path.GetFileName(d)) && ViewDiscovery.IsConfigsFolder(d))
                .Order(StringComparer.OrdinalIgnoreCase)
            : [];

    /// <summary>The documents of a configs folder in list order; exactly one has IsDefault.</summary>
    public static List<DocumentInfo> Discover(string configDir)
    {
        var documents = new List<DocumentInfo>();
        if (ViewDiscovery.IsConfigsFolder(configDir)) documents.Add(Describe(configDir, DefaultId, "", isRoot: true));
        foreach (var dir in DocumentFolders(configDir))
        {
            var folder = Path.GetFileName(dir);
            var id = folder.ToLowerInvariant();
            if (documents.Any(d => d.Id == id)) id = $"{id}-folder";
            documents.Add(Describe(dir, id, folder, isRoot: false));
        }
        documents = documents
            .OrderBy(d => d.Order).ThenBy(d => d.Folder.Length == 0 ? 0 : 1).ThenBy(d => d.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();
        // The root document is the default; a configs folder with only subfolders defaults to the first one listed.
        var defaultDoc = documents.FirstOrDefault(d => d.Folder.Length == 0) ?? documents.FirstOrDefault();
        return documents.Select(d => d with { IsDefault = ReferenceEquals(d, defaultDoc) }).ToList();
    }

    /// <summary>Finds a document by id or folder name (case-insensitive); no id gives the default document.</summary>
    public static DocumentInfo? Find(IReadOnlyList<DocumentInfo> documents, string? id) =>
        string.IsNullOrWhiteSpace(id)
            ? documents.FirstOrDefault(d => d.IsDefault)
            : documents.FirstOrDefault(d => d.Id.Equals(id, StringComparison.OrdinalIgnoreCase) || d.Folder.Equals(id, StringComparison.OrdinalIgnoreCase));

    public static DocumentMetadata ReadMetadata(string dir)
    {
        try
        {
            return ConfigFiles.ReadOptional<DocumentMetadata>(dir, ConfigFiles.Document);
        }
        catch (Exception)
        {
            // A broken appspec.document.json must not hide the document; `check` reports it.
            return new DocumentMetadata();
        }
    }

    private static DocumentInfo Describe(string dir, string id, string folder, bool isRoot)
    {
        var meta = ReadMetadata(dir);
        // Document list title comes only from appspec.document.json (not appspec.context.json "title", which is the page heading).
        var title = string.IsNullOrWhiteSpace(meta.Title)
            ? (isRoot ? "Default" : DisplayText.Humanize(folder))
            : meta.Title.Trim();
        return new DocumentInfo(id, dir, title, meta.Description, meta.Order ?? (isRoot ? 0 : 100), false) { Folder = folder };
    }
}

/// <summary>The documents of the consumer's configs folder, each read and written through its own CatalogStore.</summary>
public sealed class DocumentLibrary(string configDir)
{
    private readonly Dictionary<string, CatalogStore> stores = new(StringComparer.Ordinal);

    public string ConfigDir { get; } = configDir;

    public bool HasArchitectureOverview => File.Exists(Path.Combine(ConfigDir, "ArchitectureOverview", "index.html"));

    /// <summary>Read from disk on every call, so documents added or removed show up after Reload.</summary>
    public List<DocumentInfo> Documents() => DocumentDiscovery.Discover(ConfigDir);

    public CatalogStore Store(DocumentInfo document)
    {
        lock (stores)
        {
            if (!stores.TryGetValue(document.Dir, out var store)) stores[document.Dir] = store = new CatalogStore(document.Dir);
            return store;
        }
    }
}
