using ServiceCatalog.Catalog;
using ServiceCatalog.Cli;

// service-catalog [view|check|sync-versions|extract-templates|init] [--config <dir>] [--port <n>] [--no-browser]
//
// view               serves the catalog UI on http://127.0.0.1 and opens the browser (default)
// check              validates the configs folder
// sync-versions      refreshes appspec.versions.json from the ServiceHost repositories
// extract-templates  regenerates appspec.templates.json / appspec.examples.json from the C# models
// init               creates a starter configs/ folder (or configs/<doc>/ with --doc) and opens an AI prompt
// prompt             opens the AI prompt for a document again
//
// configs/ holds the default document; each subfolder with appspec.*.json files is another document (--doc <name>).

var options = CommandLine.Parse(args);
if (options.Help)
{
    CommandLine.PrintUsage();
    return 0;
}
if (options.Version)
{
    Console.WriteLine(CommandLine.ToolVersion);
    return 0;
}
if (options.Error is not null)
{
    Console.Error.WriteLine(options.Error);
    CommandLine.PrintUsage();
    return 2;
}
if (options.Command == "init") return Initializer.Run(options.Init);

var configDir = ConfigLocator.Resolve(options.ConfigDir);
if (configDir is null)
{
    Console.Error.WriteLine($"No {ConfigFiles.FolderName}/ folder with appspec.*.json files was found. Pass --config <dir>, or run `service-catalog init` to create one.");
    return 2;
}

var documents = DocumentDiscovery.Discover(configDir);
DocumentInfo? selected = null;
if (options.Doc is not null && (selected = DocumentDiscovery.Find(documents, options.Doc)) is null)
{
    Console.Error.WriteLine($"No document '{options.Doc}' in {configDir}. Documents: {string.Join(", ", documents.Select(d => d.IsDefault ? $"{d.Id} (default)" : d.Id))}.");
    return 2;
}
var defaultDocument = selected ?? documents.First(d => d.IsDefault);

// check and migrate cover every document unless --doc names one; the commands that read appspec.sources.json work on one document.
int ForEachDocument(Func<string, int> run)
{
    if (selected is not null || documents.Count == 1) return run(defaultDocument.Dir);
    var result = 0;
    foreach (var document in documents)
    {
        Console.WriteLine($"[{document.Id}{(document.IsDefault && document.Id != DocumentDiscovery.DefaultId ? ", default" : "")}] {Path.GetRelativePath(Environment.CurrentDirectory, document.Dir)}");
        result = Math.Max(result, run(document.Dir));
    }
    return result;
}

try
{
    return options.Command switch
    {
        "check" => ForEachDocument(CatalogChecker.Run),
        "sync-versions" => VersionSynchronizer.Run(defaultDocument.Dir),
        "extract-templates" => TemplateExtractor.Run(defaultDocument.Dir),
        "migrate" => ForEachDocument(dir => Migrator.Run(dir, options.Backup)),
        "prompt" => AiPrompt.Run(configDir, options.Doc, options.Init.Types, options.OpenBrowser),
        _ => await WebHost.RunAsync(configDir, options),
    };
}
catch (Exception error) when (options.Command != "view")
{
    Console.Error.WriteLine(error.Message);
    return 1;
}
