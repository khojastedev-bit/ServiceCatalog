using System.Reflection;
using ServiceCatalog.Catalog;

namespace ServiceCatalog.Cli;

public sealed record CommandLineOptions(
    string Command, string? ConfigDir, int Port, bool OpenBrowser, bool Help, bool Version, InitOptions Init, string? Error, bool Backup = true, string? Doc = null);

public static class CommandLine
{
    private static readonly string[] Commands = ["view", "check", "sync-versions", "extract-templates", "init", "migrate", "prompt"];

    public static CommandLineOptions Parse(string[] args)
    {
        string command = "view";
        string? configDir = null;
        string? name = null;
        string? doc = null;
        string? title = null;
        var port = 0;
        var openBrowser = true;
        var force = false;
        var backup = true;
        var list = false;
        var types = new List<string>();
        var includes = new List<string>();
        var excludes = new List<string>();
        string? error = null;

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            // --option value, --option=value, or the short form -o value.
            string? Value(params string[] options)
            {
                foreach (var option in options)
                {
                    if (arg.StartsWith(option + "=", StringComparison.Ordinal)) return arg[(option.Length + 1)..];
                    if (arg == option) return i + 1 < args.Length ? args[++i] : null;
                }
                return null;
            }
            bool Is(params string[] options) => options.Any(o => arg == o || arg.StartsWith(o + "=", StringComparison.Ordinal));
            void AddValues(List<string> target, string option, params string[] options)
            {
                var value = Value(options);
                if (string.IsNullOrWhiteSpace(value)) { error ??= $"{option} needs a value."; return; }
                target.AddRange(value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            }

            if (arg is "-h" or "--help" or "help") return new("view", null, 0, false, true, false, Empty, null);
            if (arg is "--version" or "-v") return new("view", null, 0, false, false, true, Empty, null);
            if (arg == "--no-browser") openBrowser = false;
            else if (arg == "--force") force = true;
            else if (arg == "--no-backup") backup = false;
            else if (arg == "--list") list = true;
            else if (Is("--config")) configDir = Value("--config") ?? configDir;
            else if (Is("--name")) name = Value("--name") ?? name;
            else if (Is("--doc", "-d")) doc = Value("--doc", "-d") ?? doc;
            else if (Is("--title")) title = Value("--title") ?? title;
            else if (Is("--type", "-t")) AddValues(types, "--type", "--type", "-t");
            else if (Is("--include", "-i")) AddValues(includes, "--include", "--include", "-i");
            else if (Is("--exclude", "-e")) AddValues(excludes, "--exclude", "--exclude", "-e");
            else if (Is("--port"))
            {
                if (!int.TryParse(Value("--port"), out port) || port is < 0 or > 65535) error = "--port must be a number between 0 and 65535.";
            }
            else if (i == 0 && Commands.Contains(arg)) command = arg;
            else error ??= $"Unknown argument '{arg}'.";
        }
        if (doc is not null && !DocumentName.IsValid(doc)) error ??= $"--doc '{doc}' must be a folder name: letters, digits, '-' or '_', not starting with '.' or '_'.";
        return new(command, configDir, port, openBrowser, false, false,
            new InitOptions(name, force, list, types, includes, excludes) { Doc = doc, Title = title, OpenBrowser = openBrowser, ConfigDir = configDir },
            error, backup, doc);
    }

    private static readonly InitOptions Empty = new(null, false, false, [], [], []);

    public static string ToolVersion =>
        typeof(CommandLine).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0.0.0";

    public static void PrintUsage() => Console.WriteLine($"""
        Service Catalog {ToolVersion}

        Usage: service-catalog [command] [--config <dir>] [--doc <name>]

        Commands:
          view               Open the catalog in the browser (default)
                               --port <n>     listen on this port (default: a free port)
                               --no-browser   do not open the browser
          check              Validate the configs folder
          sync-versions      Refresh {ConfigFiles.Versions} from the ServiceHost repositories
          extract-templates  Regenerate {ConfigFiles.Templates} and {ConfigFiles.Examples} from the C# models
          migrate            Convert configs from the previous format (layers/relationships) to the readable one
                               --no-backup        do not copy the old files to configs/.backup/
          init               Create sample {ConfigFiles.FolderName}/appspec.*.json files in the current directory, then open
                             a prompt for an AI coding agent that fills them in from the codebase
                               -t, --type <t>     diagram type(s): c4 (default), viewpoint, design, deployment,
                                                  dataflow, events, swimlane, paths, all; repeat or separate with commas
                               -i, --include <n>  also create appspec.<n>.json
                               -e, --exclude <n>  leave appspec.<n>.json out, e.g. -e code
                               --list             list the diagram types and their files
                               --name <system>    name of the documented system
                               --force            overwrite existing files
                               -d, --doc <name>   create a separate document in {ConfigFiles.FolderName}/<name>/ instead of the
                                                  default document in {ConfigFiles.FolderName}/
                               --title <text>     document title in the document list ({ConfigFiles.Document})
                               --no-browser       print the AI prompt's location instead of opening it
          prompt             Open the AI prompt for a document again (-d <name>, -t <type>, --no-browser)

        Options:
          --doc, -d <name>   Work on the document in {ConfigFiles.FolderName}/<name>/ (default: the files directly in
                             {ConfigFiles.FolderName}/). Without it, check validates every document.
          --version          Print the tool version

        Without --config the nearest {ConfigFiles.FolderName}/ folder containing appspec.*.json files is used.
        Each view file present (appspec.context, appspec.containers, appspec.components, appspec.code, or any other
        appspec.<name>.json) adds a view to the toolbar. Each subfolder of {ConfigFiles.FolderName}/ holding appspec.*.json files
        is a further document; the UI lists the documents first when there is more than one.
        """);
}

public static class ConfigLocator
{
    /// <summary>The explicit folder, or the nearest folder (or ./configs) holding appspec.*.json files, walking up.</summary>
    public static string? Resolve(string? explicitDir)
    {
        if (explicitDir is not null)
        {
            var full = Path.GetFullPath(explicitDir);
            return DocumentDiscovery.HasDocuments(full) ? full : null;
        }
        for (var dir = new DirectoryInfo(Environment.CurrentDirectory); dir is not null; dir = dir.Parent)
        {
            if (ViewDiscovery.IsConfigsFolder(dir.FullName))
            {
                // Inside configs/<document>/: the configs folder above it holds all the documents.
                return dir.Parent is { } parent && parent.Name.Equals(ConfigFiles.FolderName, StringComparison.OrdinalIgnoreCase)
                    ? parent.FullName
                    : dir.FullName;
            }
            if (dir.Name.Equals(ConfigFiles.FolderName, StringComparison.OrdinalIgnoreCase) && DocumentDiscovery.HasDocuments(dir.FullName)) return dir.FullName;
            var candidate = Path.Combine(dir.FullName, ConfigFiles.FolderName);
            if (DocumentDiscovery.HasDocuments(candidate)) return candidate;
        }
        return null;
    }

    /// <summary>The folder holding the documented service repositories: appspec.sources.json workspaceRoot, relative to the repository that owns configs/.</summary>
    public static string WorkspaceRoot(string configDir, SourcesDocument sources) =>
        Path.GetFullPath(Path.Combine(RepositoryRoot(configDir), sources.WorkspaceRoot));

    /// <summary>The repository that owns configs/; for a document folder (configs/&lt;name&gt;/) that is two levels up.</summary>
    public static string RepositoryRoot(string configDir)
    {
        var dir = new DirectoryInfo(Path.GetFullPath(configDir));
        var owner = dir.Parent ?? dir;
        if (!dir.Name.Equals(ConfigFiles.FolderName, StringComparison.OrdinalIgnoreCase)
            && owner.Name.Equals(ConfigFiles.FolderName, StringComparison.OrdinalIgnoreCase)
            && owner.Parent is { } repository)
        {
            owner = repository;
        }
        return owner.FullName;
    }
}

/// <summary>A document is a subfolder of configs/, so its name must be a plain folder name.</summary>
public static class DocumentName
{
    public static bool IsValid(string name) =>
        name.Length > 0 && name[0] is not ('.' or '_') && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.');
}
