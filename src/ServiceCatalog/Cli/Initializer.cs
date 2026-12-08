using System.Text.Json.Nodes;
using ServiceCatalog.Catalog;

namespace ServiceCatalog.Cli;

/// <summary>
/// `service-catalog init`: writes sample appspec.*.json files into ./configs so a project starts from a working diagram.
/// <code>
/// init                              C4 sample (context, containers, components, code, rules, sources, versions)
/// init -t viewpoint -t deployment   several diagram types at once (also: -t viewpoint,deployment)
/// init -t c4 -e code                without appspec.code.json
/// init -i arch                      also appspec.arch.json (a known facet name gives its sample, any other name a small custom view)
/// init --list                       the diagram types and their files
/// init -t deployment --doc deploy   a separate document in configs/deploy/ (the files directly in configs/ are the default document)
/// </code>
/// Afterwards it opens a prompt for an AI coding agent that replaces the samples with the real architecture (see AiPrompt).
/// </summary>
public static class Initializer
{
    public static int Run(InitOptions options)
    {
        if (options.List)
        {
            PrintTypes();
            return 0;
        }

        var system = string.IsNullOrWhiteSpace(options.Name) ? "My System" : options.Name.Trim();
        // Without --type, init creates the C4 sample; with only --include it adds just the included files.
        var types = options.Types.Count > 0 ? options.Types : options.Includes.Count > 0 ? [] : ["c4"];

        var facets = new List<TemplateFacet>();
        var templates = new List<DiagramTemplate>();
        foreach (var type in types)
        {
            if (type.Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                facets.AddRange(TemplateLibrary.Templates.SelectMany(t => t.Facets));
                templates.AddRange(TemplateLibrary.Templates);
                continue;
            }
            if (TemplateLibrary.Find(type) is not { } template)
            {
                Console.Error.WriteLine($"Unknown diagram type '{type}'. Known types: {string.Join(", ", TemplateLibrary.Templates.Select(t => t.Id))}, all. See `init --list`.");
                return 2;
            }
            facets.AddRange(template.Facets);
            templates.Add(template);
        }
        templates = templates.DistinctBy(t => t.Id).ToList();
        foreach (var name in options.Includes)
        {
            var stem = Stem(name);
            facets.Add(TemplateLibrary.FindFacet(stem) ?? TemplateLibrary.Generic(stem, DisplayText.Humanize(stem)));
        }

        var excluded = options.Excludes.Select(Stem).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var known = facets.Select(f => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var name in excluded.Where(n => !known.Contains(n))) Console.WriteLine($"note     --exclude {name}: no such file in the selected types");
        facets = facets.Where(f => !excluded.Contains(f.Name)).DistinctBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToList();
        if (facets.Count == 0)
        {
            Console.Error.WriteLine("Nothing to create: every file was excluded.");
            return 2;
        }

        // The samples are authored as complete documents; the format writer splits them into view files
        // (nodes and edges only) and the shared node-details, edge-details, and styles files.
        var model = new SpecFormat.Model { Diagrams = [] };
        var passThrough = new Dictionary<string, JsonNode>();
        AppContextDocument? context = null;
        CatalogDocument? catalog = null;
        ArchitectureDocument? architecture = null;
        CodeFlowsDocument? flows = null;
        foreach (var facet in facets)
        {
            var json = JsonNode.Parse(facet.Json.Replace("{{SYSTEM}}", system))!;
            switch (facet.Name)
            {
                case "context": context = CatalogJson.To<AppContextDocument>(json); break;
                case "containers": catalog = CatalogJson.To<CatalogDocument>(json); break;
                case "components": architecture = CatalogJson.To<ArchitectureDocument>(json); break;
                case "code": flows = CatalogJson.To<CodeFlowsDocument>(json); break;
                case "rules" or "sources" or "versions": passThrough[$"appspec.{facet.Name}.json"] = json; break;
                default: model.Diagrams.Add((facet.Name, CatalogJson.To<DiagramDocument>(json))); break;
            }
        }
        var files = SpecFormat.Write(new SpecFormat.Model { Context = context, Catalog = catalog, Architecture = architecture, Flows = flows, Diagrams = model.Diagrams });
        foreach (var (file, json) in passThrough) files[file] = json;

        var configRoot = options.ConfigDir is not null ? Path.GetFullPath(options.ConfigDir) : Path.Combine(Environment.CurrentDirectory, ConfigFiles.FolderName);
        var configDir = options.Doc is null ? configRoot : Path.Combine(configRoot, options.Doc);
        var display = options.Doc is null ? ConfigFiles.FolderName : $"{ConfigFiles.FolderName}/{options.Doc}";
        if (options.Doc is null && options.Types.Count > 0 && ViewDiscovery.IsConfigsFolder(configRoot))
        {
            Console.WriteLine($"note     {ConfigFiles.FolderName}/ already holds a document; these files are added to it. Use --doc <name> to keep them as a separate document.");
        }
        Directory.CreateDirectory(configDir);
        var written = 0;
        var shared = new HashSet<string> { ConfigFiles.NodeDetails, ConfigFiles.EdgeDetails, ConfigFiles.Styles };
        foreach (var (file, json) in files)
        {
            var path = Path.Combine(configDir, file);
            if (File.Exists(path) && shared.Contains(file) && !options.Force)
            {
                // Shared files are merged: new entries are added, existing ones are kept.
                var existing = CatalogJson.ReadNode(path).AsObject();
                var added = MergeMissing(existing, json.AsObject());
                if (added > 0) CatalogJson.Write(path, existing);
                Console.WriteLine($"merged   {display}/{file} ({added} new entries)");
                written++;
                continue;
            }
            if (File.Exists(path) && !options.Force)
            {
                Console.WriteLine($"kept     {display}/{file} (exists; use --force to overwrite)");
                continue;
            }
            CatalogJson.Write(path, json);
            Console.WriteLine($"created  {display}/{file}");
            written++;
        }

        WriteMetadata(configDir, display, options, templates);

        var documents = DocumentDiscovery.Discover(configRoot);
        var document = DocumentDiscovery.Find(documents, options.Doc) ?? documents.First();
        var docOption = document.IsDefault ? "" : $" --doc {document.Id}";
        Console.WriteLine(written > 0
            ? $"Next: run `dotnet service-catalog check{docOption}`, then `dotnet service-catalog{docOption}` to open the catalog. Each appspec.<name>.json is one toolbar view."
            : "Nothing written.");
        if (documents.Count > 1) Console.WriteLine($"Documents: {string.Join(", ", documents.Select(d => d.IsDefault ? $"{d.Id} (default)" : d.Id))}; the UI lists them first.");
        if (written > 0)
        {
            AiPrompt.Open(new PromptRequest(configRoot, document.Dir, document.Id, document.Title, document.IsDefault,
                templates.Count > 0 ? templates : AiPrompt.TypesFromFiles(document.Dir).ToList(), options.Name,
                documents.Where(d => d.Id != document.Id).ToList()), options.OpenBrowser);
        }
        return 0;
    }

    /// <summary>
    /// appspec.document.json: the title in the document list and the diagram types, so `prompt` can be re-run later.
    /// Existing values are kept; types are added to.
    /// </summary>
    private static void WriteMetadata(string configDir, string display, InitOptions options, List<DiagramTemplate> templates)
    {
        var path = Path.Combine(configDir, ConfigFiles.Document);
        var existed = File.Exists(path);
        var meta = existed ? CatalogJson.ReadNode(path) as JsonObject ?? [] : [];
        var changed = false;
        // Root document title: --title, else the diagram type name (e.g. "C4 model"); subfolder docs: --title or the folder name.
        var title = options.Title
            ?? (options.Doc is not null ? DisplayText.Humanize(options.Doc) : null)
            ?? TitleFromTemplates(templates);
        if (title is not null && (options.Title is not null || meta["title"] is null))
        {
            changed |= meta["title"]?.GetValue<string>() != title;
            meta["title"] = title;
        }
        var types = (meta["types"] as JsonArray)?.Select(t => t?.GetValue<string>()).OfType<string>().ToList() ?? [];
        foreach (var template in templates.Where(t => !types.Contains(t.Id, StringComparer.OrdinalIgnoreCase)))
        {
            types.Add(template.Id);
            changed = true;
        }
        if (types.Count > 0) meta["types"] = new JsonArray(types.Select(t => (JsonNode?)JsonValue.Create(t)).ToArray());
        if (!changed) return;
        CatalogJson.Write(path, meta);
        Console.WriteLine($"{(existed ? "updated " : "created ")} {display}/{ConfigFiles.Document}");
    }

    /// <summary>Short title from template descriptions ("C4 model: …" → "C4 model"); several types are joined with " · ".</summary>
    private static string? TitleFromTemplates(IReadOnlyList<DiagramTemplate> templates)
    {
        if (templates.Count == 0) return null;
        return string.Join(" · ", templates.Select(t =>
        {
            var colon = t.Description.IndexOf(':');
            return colon > 0 ? t.Description[..colon].Trim() : DisplayText.Humanize(t.Id);
        }));
    }

    /// <summary>Adds entries missing from target (one level deep for nodeTypes/edgeTypes); returns how many were added.</summary>
    private static int MergeMissing(JsonObject target, JsonObject source)
    {
        var added = 0;
        foreach (var (key, value) in source)
        {
            if (!target.ContainsKey(key))
            {
                target[key] = value?.DeepClone();
                added++;
            }
            else if (key is "nodeTypes" or "edgeTypes" && target[key] is JsonObject inner && value is JsonObject innerSource)
            {
                added += MergeMissing(inner, innerSource);
            }
        }
        return added;
    }

    /// <summary>Accepts "code", "appspec.code", or "appspec.code.json".</summary>
    private static string Stem(string name)
    {
        var stem = name.Trim();
        if (stem.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) stem = stem[..^".json".Length];
        if (stem.StartsWith("appspec.", StringComparison.OrdinalIgnoreCase)) stem = stem["appspec.".Length..];
        return stem.ToLowerInvariant();
    }

    private static void PrintTypes()
    {
        Console.WriteLine("Diagram types for `init --type` (several may be combined):");
        Console.WriteLine();
        foreach (var template in TemplateLibrary.Templates)
        {
            var aliases = template.Aliases.Length > 0 ? $" (also: {string.Join(", ", template.Aliases)})" : "";
            Console.WriteLine($"  {template.Id,-11}{template.Description}{aliases}");
            Console.WriteLine($"  {"",-11}files: {string.Join(", ", template.Facets.Select(f => $"appspec.{f.Name}.json"))}");
        }
        Console.WriteLine($"  {"all",-11}every type above");
        Console.WriteLine();
        Console.WriteLine("--include <name> adds appspec.<name>.json: a file name listed above gives its sample; any other name gives a small custom view.");
        Console.WriteLine("--exclude <name> leaves appspec.<name>.json out, e.g. -e code.");
    }
}

public sealed record InitOptions(string? Name, bool Force, bool List, IReadOnlyList<string> Types, IReadOnlyList<string> Includes, IReadOnlyList<string> Excludes)
{
    /// <summary>Folder name of a separate document under configs/; null for the default document (configs/ itself).</summary>
    public string? Doc { get; init; }

    /// <summary>Title of the document in the document list.</summary>
    public string? Title { get; init; }

    /// <summary>Open the AI prompt in the browser after writing the files.</summary>
    public bool OpenBrowser { get; init; } = true;

    /// <summary>--config: the configs folder to write into; default ./configs.</summary>
    public string? ConfigDir { get; init; }
}
