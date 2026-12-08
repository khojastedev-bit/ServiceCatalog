# Service Catalog

An interactive C4 viewer and editor (Context, Container, Component, Code) driven by config files, written in .NET 10 (Blazor Server + MudBlazor). This repository holds **only the tool**. Each project that documents its architecture keeps its own `configs/` folder, with one file per documentation facet, and uses the tool as a package. For PaymentApp, that project is **KnowledgeBase**.

The tool is packaged as the .NET tool **`ServiceCatalog`** for [nuget.org](https://www.nuget.org/packages/ServiceCatalog), in two channels: production `X.Y.Z` from `main` and development `X.Y.Z-dev.N` from `develop` (see [Versioning](docs/VERSIONING.md)). The source repository is [khojastedev-bit/ServiceCatalog](https://github.com/khojastedev-bit/ServiceCatalog).

## Using it in a project

```powershell
dotnet new tool-manifest                                   # once per repository, if it has none
dotnet tool install ServiceCatalog              # pins the version in .config/dotnet-tools.json
dotnet service-catalog init -t c4 --name "My System"       # sample configs/appspec.*.json; opens an AI prompt to fill them in
dotnet service-catalog check                               # validates configs/
dotnet service-catalog                                     # opens the catalog in the browser
```

`init` opens a local page with a ready-made prompt for a coding agent (Claude Code, Copilot, Cursor, …). Paste that prompt in the repository root so the agent replaces the sample files with the real architecture. Run `dotnet service-catalog prompt` later to open the same prompt again.

Other people on the project then only need `dotnet tool restore`. Ensure nuget.org is enabled as a package source.

The files are written for people: a view file holds only its groups, nodes, and edges, one line each; details and styles live in shared files keyed by id. The toolbar is built from the files: **each view file present adds a button, and a missing one removes it**. A project may hold **several documentation sets** (for example C4 and deployment): files directly in `configs/` are the default document; each `configs/<name>/` folder with `appspec.*.json` files is another. With more than one, the UI lists the documents first; open one to see its views, then **Back**.

```json
{
  "groups": { "edge": "Entry", "core": "Core services" },
  "nodes": [
    { "id": "gateway", "label": "API Gateway", "type": "service", "group": "edge" },
    { "id": "orders", "label": "Orders", "type": "service", "group": "core" }
  ],
  "edges": [
    { "id": "http-gateway-orders", "source": "gateway", "target": "orders", "type": "http", "label": "/orders" }
  ]
}
```

```text
configs/                              default document (unchanged layout for existing projects)
├── appspec.context.json              → Context view (C4 System Context)
├── appspec.containers.json           → Container view: groups, nodes, edges
├── appspec.components.json           → Component view
├── appspec.code.json                 → Code view
├── appspec.<name>.json               → a custom view, e.g. appspec.deployment.json → "Deployment"
├── appspec.document.json             title / description / order of this document     no button
├── appspec.node-details.json         per node: description, status, environments, …   no button
├── appspec.edge-details.json         per edge: condition, data model, role, …         no button
├── appspec.styles.json               node types, edge types                           no button
├── appspec.templates.json            Kafka/Redis object shapes (generated)            no button
├── appspec.examples.json             editable JSON examples                           no button
├── appspec.versions.json             catalog and ServiceHost versions (generated)     no button
├── appspec.rules.json                project-specific validation                      no button
├── appspec.sources.json              where the documented code lives                  no button
├── deployment/                       another document (init -t deployment --doc deployment)
│   └── appspec.*.json
└── events/                           another document
    └── appspec.*.json
```

See [Configuration](docs/CONFIGURATION.md) for every field. Configs in the earlier nested format are converted with `service-catalog migrate`.

| Command | What it does |
| --- | --- |
| `view` (default) | Serves the UI on 127.0.0.1 and opens the browser. Save and Reload write to and read from `configs/`. Options: `--port <n>`, `--no-browser`, `--doc <name>`. Stop with Ctrl+C. |
| `check` | Validates ids, references, values, secret-like strings, and the project's `appspec.rules.json`. Without `--doc`, every document is checked. Non-zero exit on errors. |
| `sync-versions` | Rewrites `appspec.versions.json` from each service's `VersionHelper.GetVersion` (`appspec.sources.json`). |
| `extract-templates` | Regenerates `appspec.templates.json` and `appspec.examples.json` from the services' C# models (`appspec.sources.json`). |
| `migrate` | Converts configs from the earlier nested format to the readable one (`--no-backup`). Without `--doc`, every document is migrated. |
| `init` | Writes sample `configs/appspec.*.json` files, then opens an AI prompt: `-t/--type` `c4` (default), `viewpoint`, `design`, `deployment`, `dataflow`, `events`, `swimlane`, `all`; `-i/--include <name>` adds `appspec.<name>.json`; `-e/--exclude <name>` leaves one out; `-d/--doc <name>` writes a separate document under `configs/<name>/`; `--title`, `--list`, `--name`, `--force`, `--no-browser`. |
| `prompt` | Opens the AI prompt for a document again (`-d/--doc`, `-t/--type`, `--no-browser`). |
| `--version` | Prints the tool version. |

Every command accepts `--config <dir>` and `--doc <name>`. Without `--config`, the nearest `configs/` folder containing `appspec.*.json` files is used, walking up from the current directory.

## Diagram

Each view file defines its own **node types** (shape: box, rounded, cylinder, person, ellipse, hexagon; fill and stroke colours) and **relationship types** (label, filter text, colour, dotted/dashed/solid line), so ArchiMate-style viewpoints, deployment diagrams, data flow diagrams, or event flows look like what they are. Filter buttons follow the relationship types used in the view.

Relationships are drawn as curved (cubic Bézier) edges:

- each end leaves the side of the node that faces the other end, so edges read as smooth S-curves;
- edges sharing a node side are spread along it, ordered by the position of the other end, so parallel edges stay apart;
- an edge that would pass behind another visible node is routed through a free lane between nodes instead;
- sections shrink to the nodes that are visible for the current selection.

## Releasing

Commits follow Conventional Commits (`feat:`, `fix:`, `docs:`, `chore:`, `refactor:`, ...); enable the check with `git config core.hooksPath .githooks`. GitHub Actions computes the next version, builds the package, and publishes it to nuget.org using Trusted Publishing (OIDC). Configure the NuGet trust policy as described in [Build and release](docs/BUILD-AND-RELEASE.md); no long-lived API key secret is needed in GitHub. The [Dockerfile](Dockerfile) supports local releases too. See [Versioning](docs/VERSIONING.md).

## Documentation

- [User guide](docs/USER-GUIDE.md)
- [Configuration](docs/CONFIGURATION.md)
- [Versioning](docs/VERSIONING.md)
- [Build and release](docs/BUILD-AND-RELEASE.md)
- [Version synchronization](docs/VERSION-SYNCHRONIZATION.md)
- [Development](docs/DEVELOPMENT.md)
- [Prerequisites](docs/PREREQUISITES.md)
- [Runbook](docs/RUNBOOK.md)
