using System.Diagnostics;
using System.Net;
using System.Text;
using ServiceCatalog.Catalog;

namespace ServiceCatalog.Cli;

/// <summary>What the AI prompt is about: one document of a configs folder.</summary>
public sealed record PromptRequest(
    string ConfigRoot, string DocumentDir, string DocumentId, string Title, bool IsDefault,
    IReadOnlyList<DiagramTemplate> Types, string? SystemName, IReadOnlyList<DocumentInfo> OtherDocuments);

/// <summary>
/// Builds a prompt that a coding agent (Claude Code, Copilot, Cursor, ...) can follow to replace the sample files that
/// `init` wrote with the real architecture of the repository, and opens it as a local page with a Copy button.
/// `service-catalog prompt` opens it again later.
/// </summary>
public static class AiPrompt
{
    /// <summary>`service-catalog prompt [--doc name] [-t type]`: the prompt for an existing document.</summary>
    public static int Run(string configRoot, string? docId, IReadOnlyList<string> typeIds, bool openBrowser)
    {
        var documents = DocumentDiscovery.Discover(configRoot);
        if (DocumentDiscovery.Find(documents, docId) is not { } document)
        {
            Console.Error.WriteLine($"No document '{docId}'. Documents: {string.Join(", ", documents.Select(d => d.Id))}.");
            return 2;
        }
        try
        {
            Open(RequestFor(configRoot, document, documents, typeIds), openBrowser);
            return 0;
        }
        catch (ArgumentException error)
        {
            Console.Error.WriteLine(error.Message);
            return 2;
        }
    }

    /// <summary>Builds the Markdown prompt for a document (also used by the catalog UI modal).</summary>
    public static string ForDocument(string configRoot, DocumentInfo document, IReadOnlyList<DocumentInfo> allDocuments, IReadOnlyList<string>? typeIds = null) =>
        Build(RequestFor(configRoot, document, allDocuments, typeIds ?? []));

    private static PromptRequest RequestFor(string configRoot, DocumentInfo document, IReadOnlyList<DocumentInfo> allDocuments, IReadOnlyList<string> typeIds)
    {
        var types = new List<DiagramTemplate>();
        foreach (var id in typeIds.Count > 0 ? typeIds : DocumentDiscovery.ReadMetadata(document.Dir).Types ?? [])
        {
            if (TemplateLibrary.Find(id) is { } template) types.Add(template);
            else if (typeIds.Count > 0)
                throw new ArgumentException($"Unknown diagram type '{id}'. Known types: {string.Join(", ", TemplateLibrary.Templates.Select(t => t.Id))}.");
        }
        if (types.Count == 0) types.AddRange(TypesFromFiles(document.Dir));
        return new PromptRequest(configRoot, document.Dir, document.Id, document.Title, document.IsDefault,
            types.DistinctBy(t => t.Id).ToList(), null, allDocuments.Where(d => d.Id != document.Id).ToList());
    }

    /// <summary>The diagram types whose view files are present, for documents created before types were recorded.</summary>
    public static IEnumerable<DiagramTemplate> TypesFromFiles(string dir)
    {
        var files = ViewDiscovery.FacetFiles(dir).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return TemplateLibrary.Templates.Where(t => t.Facets.Any(f => f.Name is not ("rules" or "sources" or "versions") && files.Contains($"appspec.{f.Name}.json")));
    }

    /// <summary>Writes the prompt as Markdown and as a page with a Copy button, then opens the page.</summary>
    public static void Open(PromptRequest request, bool openBrowser)
    {
        var markdown = Build(request);
        var folder = Path.Combine(Path.GetTempPath(), "service-catalog");
        Directory.CreateDirectory(folder);
        var repository = Slug(new DirectoryInfo(ConfigLocator.RepositoryRoot(request.DocumentDir)).Name);
        var stem = $"ai-prompt-{repository}-{Slug(request.DocumentId)}";
        var markdownPath = Path.Combine(folder, stem + ".md");
        var htmlPath = Path.Combine(folder, stem + ".html");
        File.WriteAllText(markdownPath, markdown);
        File.WriteAllText(htmlPath, Html(request, markdown));
        var url = new Uri(htmlPath).AbsoluteUri;

        Console.WriteLine();
        Console.WriteLine("AI prompt: give it to a coding agent (Claude Code, Copilot, Cursor, ...) to fill in these files from the codebase.");
        Console.WriteLine($"  page      {url}");
        Console.WriteLine($"  markdown  {markdownPath}");
        if (!openBrowser) return;
        try
        {
            Process.Start(new ProcessStartInfo(htmlPath) { UseShellExecute = true });
        }
        catch (Exception error)
        {
            Console.WriteLine($"  Open the page in a browser ({error.Message}).");
        }
    }

    public static string Build(PromptRequest request)
    {
        var repositoryRoot = ConfigLocator.RepositoryRoot(request.DocumentDir);
        var target = Relative(repositoryRoot, request.DocumentDir);
        var docOption = request.IsDefault ? "" : $" --doc {request.DocumentId}";
        var files = ViewDiscovery.FacetFiles(request.DocumentDir).ToList();
        var viewFiles = files.Where(f => !ViewDiscovery.DataFiles.Contains(f)).ToList();
        var system = string.IsNullOrWhiteSpace(request.SystemName) ? "the system in this repository" : $"\"{request.SystemName}\"";
        var types = request.Types.Count > 0 ? request.Types : [];

        var b = new StringBuilder();
        b.AppendLine($"# Task: document the architecture of {system} for Service Catalog");
        b.AppendLine();
        b.AppendLine("You are working in a repository that uses **Service Catalog** (`dotnet service-catalog`), a .NET tool that draws interactive");
        b.AppendLine("architecture diagrams from JSON config files. `service-catalog init` has just written **sample** files about a fictional shop.");
        b.AppendLine("Your job is to replace that sample content with the **real** architecture of this codebase, found by reading the code.");
        b.AppendLine();
        b.AppendLine("## Where");
        b.AppendLine();
        b.AppendLine($"- Repository root: `{repositoryRoot}`");
        b.AppendLine($"- Document folder (edit only files in here{(request.OtherDocuments.Any(d => d.Folder.Length > 0) && request.DocumentDir == request.ConfigRoot ? ", not in its subfolders" : "")}): `{target}/`");
        b.AppendLine($"- Document: **{request.Title}** (id `{request.DocumentId}`{(request.IsDefault ? ", the default document" : "")})");
        if (types.Count > 0) b.AppendLine($"- Diagram type: {string.Join("; ", types.Select(t => $"**{t.Id}** — {t.Description}"))}");
        if (request.OtherDocuments.Count > 0)
        {
            b.AppendLine($"- Other documents in this configs folder (read them for consistent names and ids, but do not change them): " +
                         string.Join(", ", request.OtherDocuments.Select(d => $"`{Relative(repositoryRoot, d.Dir)}/` ({d.Title})")));
        }
        b.AppendLine();
        b.AppendLine("Files in the document folder now:");
        b.AppendLine();
        foreach (var file in files) b.AppendLine($"- `{file}` — {Purpose(file)}");
        b.AppendLine();

        b.AppendLine("## Steps");
        b.AppendLine();
        b.AppendLine($"1. **Learn the format from the samples.** Read every file in `{target}/`. They are valid, so copy their structure, then");
        b.AppendLine("   discard the fictional content (shop, orders, payments, ...) completely — nothing from the sample may remain unless it really exists here.");
        b.AppendLine("2. **Survey the codebase.** Find the deployable units and what connects them. Useful sources:");
        b.AppendLine("   solution and project files (`*.sln`, `*.csproj`, `package.json`, ...), `Program.cs`/`Startup.cs`, `Dockerfile`, `docker-compose*.yml`,");
        b.AppendLine("   Kubernetes/Helm manifests, CI pipelines, `appsettings*.json` (connection names, topics, URLs — never copy secret values),");
        b.AppendLine("   HTTP/gRPC clients, controllers and endpoints, Kafka/RabbitMQ producers and consumers, `DbContext`s and repositories, Redis/cache usage.");
        b.AppendLine("   If `appspec.sources.json` exists and its `workspaceRoot` points at sibling repositories, survey those too.");
        b.AppendLine("3. **Write the files** described below. Prefer fewer, accurate elements over many guessed ones.");
        b.AppendLine($"4. **Validate:** run `dotnet service-catalog check{docOption}` from the repository root and fix every error until it prints `catalog ok`.");
        b.AppendLine($"5. **Report:** list what you documented, what you could not verify (marked as placeholders), and suggest running `dotnet service-catalog{docOption}` to view it.");
        b.AppendLine();

        if (types.Count > 0)
        {
            b.AppendLine("## What each view must show");
            b.AppendLine();
            foreach (var type in types) b.AppendLine(Guidance(type.Id));
        }
        else if (viewFiles.Count > 0)
        {
            b.AppendLine("## Views");
            b.AppendLine();
            b.AppendLine($"Each of these files is one toolbar view: {string.Join(", ", viewFiles.Select(f => $"`{f}`"))}. Keep the file names; fill each with what its name says.");
            b.AppendLine();
        }

        b.AppendLine(FormatReference);
        b.AppendLine("## Rules");
        b.AppendLine();
        b.AppendLine($"- Change only files inside `{target}/`. Do not rename the files; a view file you have nothing real for may be deleted (its toolbar button disappears).");
        b.AppendLine("- Keep `appspec.document.json` (the document's title in the document list); you may improve its `title` and `description`.");
        b.AppendLine("- Ids are lowercase kebab-case (`order-service`, `sql.orders`), stable, and derived from real names. The same element uses the same id in every view.");
        b.AppendLine("- Edge ids are unique across all view files of this document. Every edge's `source` and `target` exists in the same view file.");
        b.AppendLine("- Every node `type` and edge `type` is built in or declared in `appspec.styles.json`; add new types there with a shape and colours.");
        b.AppendLine("- Labels are English. If the code or docs use another language, keep the original as `localName` in `appspec.node-details.json`.");
        b.AppendLine("- Never write secrets: no passwords, tokens, API keys, private keys, real connection strings, or confidential hosts/IPs. Use");
        b.AppendLine("  `HTTP_ADDRESS_TODO`, `GRPC_ADDRESS_TODO`, `ACCESS_NOTE_TODO` for addresses you cannot or must not state.");
        b.AppendLine("- Do not invent. Something you believe exists but could not confirm in code gets `\"status\": \"placeholder\"` in node-details and a");
        b.AppendLine("  description saying what is unverified.");
        b.AppendLine("- Generated files (`appspec.templates.json`, `appspec.examples.json`, `appspec.versions.json`) are produced by `extract-templates` and");
        b.AppendLine("  `sync-versions`; leave them as they are unless they are sample leftovers, in which case reduce them to `{}` (versions: keep the `version` field).");
        b.AppendLine("- JSON is written one node or edge per line, as in the samples. Comments (`// ...`) are allowed.");
        return b.ToString();
    }

    private static string Purpose(string file) => file switch
    {
        ConfigFiles.Context => "C4 System Context view: the system, its people, and external systems",
        ConfigFiles.Catalog => "C4 Container view: groups (columns), nodes, edges",
        ConfigFiles.Architecture => "C4 Component view: components per container",
        ConfigFiles.CodeFlows => "C4 Code view: classes and methods per container and relationship type",
        ConfigFiles.NodeDetails => "shared: per node id — description, status, localName, environments, classes",
        ConfigFiles.EdgeDetails => "shared: per edge id — condition, dataModel, role, delivery, type-specific fields",
        ConfigFiles.Styles => "shared: node types (shape, colours) and edge types (label, colour, line)",
        ConfigFiles.Rules => "project-specific validation used by `check`",
        ConfigFiles.Sources => "where the documented code lives (for sync-versions / extract-templates)",
        ConfigFiles.Versions => "generated by sync-versions",
        ConfigFiles.Templates => "generated by extract-templates",
        ConfigFiles.Examples => "generated by extract-templates, then curated",
        ConfigFiles.Document => "title, description, and order of this document in the document list",
        _ => $"a view: \"{DisplayText.Humanize(ViewDiscovery.DiagramId(file))}\" — groups, nodes, edges",
    };

    private static string Guidance(string typeId) => typeId switch
    {
        "c4" => """
            ### C4 model (`context`, `containers`, `components`, `code`)

            - **appspec.containers.json** is the backbone. Nodes: every deployable service/app (one per runnable project or container image),
              every database, message broker topic or broker, cache, and every external system or user group it talks to. Groups (columns), left to right,
              e.g. clients/actors → entry (gateways, BFFs) → core services → infrastructure (SQL, Kafka, Redis) → external systems.
              Edges with built-in types: `http` (HTTP/gRPC calls; label = route or client name), `kafka` (label = topic; one edge producer→topic-owner or
              producer→consumer as in the sample), `sql` (label = DbContext or schema), `redis` (label = key pattern).
            - **appspec.context.json**: `title`, `system` (id, label, description), and which container groups are `actors` and `external`;
              everything else collapses into the one software system.
            - **appspec.components.json**: for each important container, its main modules (API, Application, Domain, Persistence, Messaging, ...)
              as nodes whose `group` is the container id. Name them so the tool can infer edges ("Persistence" takes SQL edges, "API" incoming HTTP).
            - **appspec.code.json**: per container and relationship type, the real classes and methods that write/read (Kafka, SQL),
              call/handle (HTTP: `callers`, `handlers`, `acl`). Only classes you found in code.
            - **appspec.edge-details.json**: for each edge, `condition` (when/why), `dataModel` (message, DTO, entity), `role`, `delivery`.
            - **appspec.sources.json**: `workspaceRoot` and the other keys only if they apply; **appspec.rules.json**: list must-exist nodes in `requiredNodes`.

            """,
        "viewpoint" => """
            ### ArchiMate-style viewpoints (`business`, `application`, `technology`)

            - **business**: actors and roles (who uses the system), business processes and business services they use. Derive them from
              user-facing features, API areas, and domain names — not from technical classes.
            - **application**: application components (services/apps), application interfaces (public APIs), and data objects; edges show
              serving, flow, and access relationships.
            - **technology**: nodes and system software the components run on (containers, clusters, databases, brokers, caches, gateways), and
              the networks between them. Use deployment manifests and infrastructure code.
            - Use the same id for an application component in every view where it appears.

            """,
        "design" => """
            ### Architectural design (`layers`, `hexagonal`)

            - **layers**: the layered architecture of the solution. Groups are layers (e.g. Presentation, Application, Domain, Infrastructure);
              nodes are projects or top-level namespaces; edges are compile-time dependencies (project references, `using` of another layer).
              Show violations (a lower layer depending on a higher one) as edges too and mention them in edge-details `condition`.
            - **hexagonal**: the core (domain + use cases), its ports (interfaces the core owns: repositories, gateways, publishers),
              and adapters (controllers, consumers, EF repositories, HTTP clients, message publishers) that implement or drive those ports.
              Driving adapters on the left, driven adapters on the right.

            """,
        "deployment" => """
            ### Deployment (`deployment`)

            - Read `Dockerfile`s, `docker-compose*.yml`, Kubernetes/Helm/Kustomize manifests, Terraform/Bicep, and CI/CD pipelines.
            - Groups: users/clients → edge (DNS, CDN, ingress, API gateway, load balancer) → workloads (deployments, stateful sets, cron jobs,
              functions; one node per workload) → managed/data services (databases, brokers, caches, object storage) → external services.
            - Node details: per workload the `environments` it runs in, with `HTTP_ADDRESS_TODO`-style placeholders instead of real hosts.
            - Edges: network traffic between them (protocol and port in the label), not code dependencies.

            """,
        "dataflow" => """
            ### Data flow diagram (`dataflow`)

            - External entities (users, partner systems), processes (services or significant use cases that transform data), and data stores
              (databases, caches, files, topics that retain data).
            - Every edge is a data flow labelled with **the data** that moves (e.g. "Payment request", "Settlement file"), not the protocol.
            - Use groups for trust boundaries (Internet, DMZ, internal network, third party) so boundary-crossing flows are visible.
            - Edge details: `dataModel` = the DTO/entity/message type; `condition` = when the flow happens. Note personal or sensitive data in the
              description, never the data itself.

            """,
        "events" => """
            ### Event-driven flows (`events`)

            - Producers → topics/queues/exchanges → consumers. Find them from Kafka/RabbitMQ/Service Bus producer and consumer code, consumer
              group configuration, and topic names in `appsettings*.json`.
            - One node per topic (hexagon) with the real topic name as its label; edges `publishes` (producer→topic) and `consumes` (topic→consumer),
              using the edge types declared in `appspec.styles.json`.
            - Edge details: `dataModel` = message type, `condition` = the business event that triggers publishing or what the consumer does,
              `delivery` = `async`. Include retry/dead-letter topics if they exist.

            """,
        "swimlane" => """
            ### Swimlane / process (`swimlane`)

            - One **group (column) per lane**: a person/role, a service, or an external party that owns steps in the process.
              Left-to-right order should match the usual hand-off direction (e.g. customer → gateway → core service → provider).
            - Nodes are **numbered process steps** (and decisions) that belong in that lane — not deployable containers.
              Prefer shapes: start/end = ellipse, step = rounded, decision = hexagon.
            - Edges are sequence and hand-offs: `next` inside a lane, `handoff` across lanes, `reject` for failure paths.
              Label edges with the channel or message (HTTPS, gRPC, event name), and put when/why in edge-details `condition`.
            - Derive the process from real API flows, saga/orchestration code, and user journeys — one primary happy path plus important failure branches.
              Keep ids stable and kebab-case (`create-order`, `payment-ok`).

            """,
        "paths" => """
            ### Entry paths (`paths`)

            Keep `"focus": "downstream"`. The opening canvas draws **only entries**, one group (column) per type: `rest`, `grpc`, `consumer`.
            Container, context, and exception nodes stay in the file but are hidden until an entry is selected.

            - **Entry nodes**:
              - `rest` — HTTP method and route (`POST /orders`). Node details: what it does, and `environments` with `http` and `access` (`HTTP_ADDRESS_TODO`, `ACCESS_NOTE_TODO` when the address must not be written).
              - `grpc` — service and method. Node details: what it does, and `environments` with `grpc` and `access` (`GRPC_ADDRESS_TODO`).
              - `consumer` — consumer name. Node details: `topic`, `group` when one exists, and what handling the message produces.
            - **At most five entries per type on this view.** Rank them by how often the route, method, or topic is referenced in the codebase, and keep the five most referenced. When a type has more than five, add one `more` node in that same group, id `more-rest`, `more-grpc`, or `more-consumer`. It is drawn as a badge reading `...more` at the bottom of the category, not as an entry shape. Put every entry of that type, and nothing else, in `appspec.paths-rest.json`, `appspec.paths-grpc.json`, or `appspec.paths-consumer.json`. Clicking More opens that view. Do not add a More node when the type has five or fewer entries.
            - **Selecting an entry reveals its path and only the exceptions that path names.** Edges go from that entry toward the result: the entry's `service` container, then the `database` or `cache` that holds the result and, when the code calls outside, the `external-system` or `person` context. Trace the entry's action and the methods it calls. Add an `exception` node and a `raises` edge, with no `condition`, only for an exception type written explicitly there (`throw new`, `catch`, or a named exception type). Everything else is one node labelled `Exception`. Do not attach every exception type declared in the service. Do not attach another entry's steps, and do not draw these nodes before the entry is selected.
            - Also record the two C4 choices in node details, so the reader can tell container from context:
              `{"continuations":{"container":{"id":"orders","label":"Orders","template":"container"},"context":{"id":"bank","label":"Bank","template":"context"}}}`.
              Use `null` when that side does not exist.
            - Something you could not confirm in code gets `"status": "placeholder"` and a description of what is unverified.

            """,
        _ => "",
    };

    private const string FormatReference = """
        ## Format reference

        A **view file** (`appspec.containers.json` or any `appspec.<name>.json` that is not a shared file) holds only the diagram:

        ```json
        {
          "name": "Deployment", "title": "Production deployment", "order": 100,
          "groups": { "edge": "Entry", "core": { "title": "Core services", "style": "core" }, "infra": "Infrastructure" },
          "nodes": [
            { "id": "gateway", "label": "API Gateway", "type": "service", "group": "edge" },
            { "id": "sql.orders", "label": "Orders database", "type": "database", "group": "infra" }
          ],
          "edges": [
            { "id": "sql-gateway-orders", "source": "gateway", "target": "sql.orders", "type": "sql", "label": "OrdersDbContext" }
          ]
        }
        ```

        - `groups`: the columns, left to right; `style` (`core`, `provider`, `client`) adds emphasis. Nodes without a declared group go to "Other".
        - `name`/`title`/`order` are optional for custom views (button text, heading, toolbar position; built-in views use 10–40).
        - Edge types built in: `kafka`, `sql`, `http`, `redis`; node types built in: `database` (cylinder), `person`.

        **appspec.node-details.json** — keyed by node id, all optional:
        `{ "gateway": { "description": "...", "status": "placeholder", "localName": "...", "environments": { "production": { "http": "HTTP_ADDRESS_TODO", "grpc": "GRPC_ADDRESS_TODO", "access": "ACCESS_NOTE_TODO" } }, "classes": { "OrderRepository": ["Add", "Find"] } } }`

        **appspec.edge-details.json** — keyed by edge id, all optional:
        `{ "kafka-order-created": { "condition": "An order was placed", "dataModel": "OrderCreated", "role": "producer", "delivery": "async" } }`
        (`role`: producer, consumer, read-write, calls; `delivery`: sync, async; any other field is shown as a type-specific detail.)

        **appspec.styles.json**:
        `{ "nodeTypes": { "topic": { "label": "Topic", "shape": "hexagon", "fill": "#fff7ed", "stroke": "#f97316" } }, "edgeTypes": { "publishes": { "label": "Publishes", "short": "Publish", "color": "#f97316", "line": "dashed" } } }`
        (shapes: box, rounded, cylinder, person, ellipse, hexagon; lines: dotted, dashed, solid.)

        **appspec.document.json**: `{ "title": "Deployment", "description": "Where each service runs", "order": 100, "types": ["deployment"] }`

        """;

    private static string Html(PromptRequest request, string markdown)
    {
        var title = WebUtility.HtmlEncode($"AI prompt — {request.Title}");
        var folder = WebUtility.HtmlEncode(Relative(ConfigLocator.RepositoryRoot(request.DocumentDir), request.DocumentDir) + "/");
        var docOption = request.IsDefault ? "" : $" --doc {request.DocumentId}";
        return $$"""
            <!doctype html>
            <html lang="en">
            <head>
            <meta charset="utf-8" />
            <meta name="viewport" content="width=device-width, initial-scale=1" />
            <title>{{title}}</title>
            <style>
              :root { --bg: #f7f9fb; --card: #fff; --ink: #172033; --muted: #5b6577; --line: #d9dee7; --accent: #d22027; --code: #f1f4f8; }
              @media (prefers-color-scheme: dark) { :root { --bg: #11151c; --card: #1a2029; --ink: #e6eaf0; --muted: #9aa4b2; --line: #2c3440; --code: #121821; } }
              * { box-sizing: border-box; }
              body { margin: 0; background: var(--bg); color: var(--ink); font: 15px/1.55 system-ui, -apple-system, "Segoe UI", sans-serif; }
              main { max-width: 980px; margin: 0 auto; padding: 32px 16px 48px; }
              h1 { margin: 0 0 6px; font-size: 24px; }
              .sub { margin: 0 0 24px; color: var(--muted); }
              ol { padding-left: 20px; margin: 0 0 24px; }
              code { background: var(--code); border: 1px solid var(--line); border-radius: 4px; padding: 1px 5px; font-size: 13px; }
              .card { background: var(--card); border: 1px solid var(--line); border-radius: 10px; overflow: hidden; }
              .bar { display: flex; gap: 8px; align-items: center; justify-content: space-between; padding: 10px 12px; border-bottom: 1px solid var(--line); }
              .bar span { color: var(--muted); font-size: 13px; }
              button { font: inherit; font-weight: 600; color: #fff; background: var(--accent); border: 0; border-radius: 6px; padding: 7px 16px; cursor: pointer; }
              button:focus-visible { outline: 2px solid var(--ink); outline-offset: 2px; }
              textarea { display: block; width: 100%; min-height: 60vh; margin: 0; padding: 14px; border: 0; resize: vertical; background: var(--card); color: var(--ink);
                         font: 13px/1.5 ui-monospace, SFMono-Regular, Consolas, monospace; }
            </style>
            </head>
            <body>
            <main>
              <h1>{{title}}</h1>
              <p class="sub">Sample files were written to <code>{{folder}}</code>. This prompt asks an AI coding agent to replace them with your real architecture.</p>
              <ol>
                <li>Copy the prompt below.</li>
                <li>Open an AI coding agent (Claude Code, GitHub Copilot agent, Cursor, ...) in the repository root and paste it.</li>
                <li>Review its changes, then run <code>dotnet service-catalog check{{docOption}}</code> and <code>dotnet service-catalog{{docOption}}</code>.</li>
              </ol>
              <div class="card">
                <div class="bar"><span>Prompt (Markdown)</span><button id="copy" type="button">Copy prompt</button></div>
                <textarea id="prompt" readonly spellcheck="false" aria-label="AI prompt">{{WebUtility.HtmlEncode(markdown)}}</textarea>
              </div>
            </main>
            <script>
              const button = document.getElementById('copy');
              const text = document.getElementById('prompt');
              button.addEventListener('click', async () => {
                try { await navigator.clipboard.writeText(text.value); }
                catch { text.select(); document.execCommand('copy'); }
                button.textContent = 'Copied';
                setTimeout(() => button.textContent = 'Copy prompt', 1500);
              });
            </script>
            </body>
            </html>
            """;
    }

    private static string Relative(string root, string dir) => Path.GetRelativePath(root, dir).Replace('\\', '/');

    private static string Slug(string text)
    {
        var slug = new string(text.ToLowerInvariant().Select(c => char.IsAsciiLetterOrDigit(c) ? c : '-').ToArray()).Trim('-');
        return slug.Length == 0 ? "configs" : slug;
    }
}
