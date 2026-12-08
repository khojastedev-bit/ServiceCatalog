# Configuration

A project documents its architecture in a `configs/` folder of `appspec.*.json` files. The files are written for people:

- **a view file holds only the diagram:** its groups (columns), its nodes, and its edges, one line each;
- **everything else is in shared files keyed by id:** node details, edge details, and styles.

```text
configs/                        default document (same layout every project already had)
├── appspec.containers.json     the Container view: groups, nodes, edges
├── appspec.<name>.json         any other view, e.g. appspec.deployment.json
├── appspec.document.json       optional: title, description, order, types for this document
├── appspec.node-details.json   per node: description, status, environments, classes, ...
├── appspec.edge-details.json   per edge: condition, data model, role, delivery, ...
├── appspec.styles.json         node types (shape, colours) and edge types (label, colour, line)
└── deployment/                 another document: a full configs folder of its own
    └── appspec.*.json
```

Existing projects that only have files directly in `configs/` keep working: that folder is the single (default) document. Extra documentation sets live in subfolders so older configs do not need to move.

A view file looks like this:

```json
{
  "groups": {
    "edge": "Entry",
    "core": { "title": "Core services", "style": "core" },
    "infra": "Infrastructure and storage"
  },
  "nodes": [
    { "id": "gateway", "label": "API Gateway", "type": "service", "group": "edge" },
    { "id": "orders", "label": "Orders", "type": "service", "group": "core" },
    { "id": "sql.orders", "label": "Orders database", "type": "database", "group": "infra" }
  ],
  "edges": [
    { "id": "http-gateway-orders", "source": "gateway", "target": "orders", "type": "http", "label": "/orders" },
    { "id": "sql-orders", "source": "orders", "target": "sql.orders", "type": "sql", "label": "OrdersDbContext" }
  ]
}
```

Comments (`// ...`) and trailing commas are accepted when files are edited by hand. Saving from the UI rewrites the file without comments.

## Documents

A **document** is one complete set of `appspec.*.json` files (views, details, styles, rules, …).

| Location | Meaning |
| --- | --- |
| `configs/` itself | the **default** document — same layout as before documents existed |
| `configs/<name>/` | another document, id `<name>` (folder name, case-insensitive) |

When more than one document exists, the UI opens on a document list; after you pick one, its view buttons appear with a **Back** button. `service-catalog --doc <name>` (or `?doc=<name>`) opens that document directly.

### appspec.document.json

Optional metadata for the document list. Every field is optional.

```json
{ "title": "Deployment", "description": "Where each service runs", "order": 100, "types": ["deployment"] }
```

| Field | Meaning |
| --- | --- |
| `title` | name in the document list and the Back label. For the **default** document (files in `configs/` itself), set this here — do not use `appspec.context.json` `title` (that is only the page heading while a view is open). Default if omitted: humanized folder name, or `Default` for the root. `init` writes e.g. `C4 model` from the chosen type. |
| `description` | second line / tooltip |
| `order` | list position, ascending (default `0` for the root document, `100` for others) |
| `types` | diagram types `init` created, used by `prompt` to tailor the AI instructions |

`init` writes or updates this file. Folders whose names start with `.` or `_`, and `ArchitectureOverview/`, are never treated as documents.

## Starting from a sample: init

`init` writes working sample files into `./configs` (or `./configs/<name>/` with `--doc`). Every sample passes `check` and renders. Afterwards it opens a local HTML page with a prompt for an AI coding agent that should replace the samples with the real architecture of the repository (`prompt` opens that page again).

```powershell
dotnet service-catalog init                               # C4 (the default) into configs/
dotnet service-catalog init -t viewpoint -t deployment    # several types; also -t viewpoint,deployment
dotnet service-catalog init -t c4 -e code                 # without appspec.code.json
dotnet service-catalog init -i arch                       # add appspec.arch.json to an existing folder
dotnet service-catalog init -t deployment --doc deployment --title "Deployment"
dotnet service-catalog init --list                        # the types and their files
dotnet service-catalog prompt                             # open the AI prompt again
dotnet service-catalog prompt --doc deployment
```

| `--type` / `-t` | View files | Shows |
| --- | --- | --- |
| `c4` (default) | context, containers, components, code (+ rules, sources, versions) | the four C4 levels of a small shop: people, services, Kafka, Redis, SQL, external systems |
| `viewpoint` (`archimate`) | business, application, technology | ArchiMate-style layer viewpoints |
| `design` (`architecture`) | layers, hexagonal | layered architecture and ports & adapters |
| `deployment` | deployment | users, edge, cluster workloads, managed data services |
| `dataflow` (`dfd`) | dataflow | external entities, processes, data stores, data flows |
| `events` (`event-driven`) | events | producers, topics, consumers |
| `swimlane` (`process`) | swimlane | one column per actor/service, process steps and hand-offs |
| `all` | all of the above | |

- `--include` / `-i <name>` adds `appspec.<name>.json`: a name from the table gives that sample, any other name a small custom view. With only `--include`, nothing else is created.
- `--exclude` / `-e <name>` leaves `appspec.<name>.json` out.
- `--doc` / `-d <name>` writes into `configs/<name>/` as a separate document instead of the default document in `configs/`.
- `--title <text>` sets the document title in `appspec.document.json`.
- `--no-browser` prints the AI prompt paths instead of opening the page.
- The shared files (`node-details`, `edge-details`, `styles`) are merged: new entries are added and existing ones kept. Other files that already exist are kept unless `--force` is given. `--name` sets the system name in the samples.

## Views come from the files

The toolbar shows **one button per view file that exists**. Add a file and its button appears (after Reload); remove it and the button is gone.

| File | Toolbar button |
| --- | --- |
| `appspec.context.json` | **Context** (C4 System Context) |
| `appspec.containers.json` | **Container** (C4 Container) |
| `appspec.components.json` | **Component** (C4 Component) |
| `appspec.code.json` | **Code** (C4 Code) |
| `appspec.<name>.json` (any other name) | a custom view, e.g. `appspec.deployment.json` → **Deployment** |

These files never add a button: `appspec.document.json`, `appspec.node-details.json`, `appspec.edge-details.json`, `appspec.styles.json`, `appspec.templates.json`, `appspec.examples.json`, `appspec.versions.json`, `appspec.rules.json`, `appspec.sources.json`, and the `ArchitectureOverview/` folder (opened by **Overview ↗**).

## View files: groups, nodes, edges

Used by `appspec.containers.json` and every custom view.

| Field | Meaning |
| --- | --- |
| `groups` | the columns, left to right: `"id": "Title"`, or `"id": { "title": "...", "style": "core" }` (`style`: `core`, `provider`, or `client` for emphasis) |
| node `id` | unique id; the same id in several views means the same element, so its details are shared |
| node `label` | text shown in the box. In a custom view it may be left out to use the label from `appspec.containers.json` |
| node `type` | node type from `appspec.styles.json` (shape and colours); e.g. `service`, `database` |
| node `group` | the column; nodes in no declared group go to an "Other" column |
| edge `id` | unique across all view files; used to find the edge's details. Optional: without it the id is `type:source->target` |
| edge `source`, `target` | node ids in the same file |
| edge `type` | edge type from `appspec.styles.json`; built in: `kafka`, `sql`, `http`, `redis` |
| edge `label` | short text: topic, route, store, or key |

Custom views may also set `name` (button text; default: the humanized file name), `title` (heading; default: the name), and `order` (button position; built-in views use 10–40, default 100).

**Inline details.** Any detail field (see below) may also be written directly on a node or edge in its view file; an inline value wins over the shared file. `migrate` uses this only when two views give the same id different values.

## appspec.node-details.json

Keyed by node id. Every field is optional.

```json
{
  "gateway": {
    "description": "Routes public requests to the core services.",
    "status": "placeholder",
    "localName": "دروازه",
    "environments": {
      "local": { "http": "HTTP_ADDRESS_TODO", "grpc": "GRPC_ADDRESS_TODO", "access": "ACCESS_NOTE_TODO" },
      "production": { "http": "HTTP_ADDRESS_TODO", "grpc": "GRPC_ADDRESS_TODO", "access": "ACCESS_NOTE_TODO" }
    }
  },
  "orders.persistence": {
    "description": "Database access.",
    "classes": { "OrderRepository": ["Add", "Find"] }
  }
}
```

| Field | Meaning |
| --- | --- |
| `description` | shown in the detail panel (Persian text is shown with an English fallback) |
| `status` | `placeholder` draws a dashed border; the default is `present` |
| `localName` | the original (e.g. Persian) name when the label is its English form |
| `environments` | per environment id: `http`, `grpc`, `access`, and an optional `name` (default: the humanized id). Nodes with environments get the ★ address dialog |
| `classes` | for components: `{ "ClassName": ["Method", ...] }` |

## appspec.edge-details.json

Keyed by edge id. Every field is optional.

```json
{
  "kafka-order-created": { "condition": "An order was placed", "dataModel": "OrderCreated", "role": "producer", "delivery": "async" },
  "redis-orders": { "condition": "Caches order summaries", "role": "read-write", "delivery": "sync", "keys": "orders:{id}", "cachedValue": "OrderSummary", "reason": "Fast order lookups" }
}
```

| Field | Meaning |
| --- | --- |
| `condition` | when or why the interaction happens |
| `dataModel` | the data exchanged |
| `role` | `producer`, `consumer`, `read-write`, `calls` |
| `delivery` | `sync`, `async` |
| any other field | a type-specific detail shown in the panel, e.g. `keys`, `cachedValue`, `reason` for caches |

## appspec.styles.json

Node types (a node's `type`) and edge types (an edge's `type`).

```json
{
  "nodeTypes": {
    "database": { "label": "Database", "shape": "cylinder", "fill": "#eef6ff", "stroke": "#2563eb" },
    "topic": { "label": "Topic", "shape": "hexagon", "fill": "#fff7ed", "stroke": "#f97316" }
  },
  "edgeTypes": {
    "publishes": { "label": "Publishes", "short": "Publish", "color": "#f97316", "line": "dashed" }
  }
}
```

| Node type field | Meaning |
| --- | --- |
| `label` | name of the type (tooltip) |
| `shape` | `box` (default), `rounded`, `cylinder`, `person`, `ellipse`, `hexagon` |
| `fill`, `stroke` | colours |

| Edge type field | Meaning |
| --- | --- |
| `label` | name in the detail panel and relationship list |
| `short` | text of the filter button |
| `color` | colour of the edge, arrow, filter button, and list rows |
| `line` | `dotted` (default), `dashed`, `solid` |

- Built in: edge types `kafka`, `sql`, `http`, `redis`; node types `database` (cylinder) and `person`. The styles file may override them.
- A view may carry its own `"styles": { "nodeTypes": ..., "edgeTypes": ... }` for types that apply only there.
- Filter buttons are built from the edge types used in the current view. `check` reports an edge type that is neither built in nor declared, and an unknown shape.

## appspec.context.json

Settings for the C4 Context view, which is derived from `appspec.containers.json`: everything outside the actor and external groups is collapsed into one software system.

```json
{
  "title": "Service Catalog",
  "system": { "id": "payment-app-system", "label": "PaymentApp", "description": "Payment platform." },
  "actors": ["client"],
  "external": ["external"]
}
```

- `title`: the heading of the UI. `system.caption` changes the text in the system box (default: "<label>\nSoftware System"). `sections` (`actors`, `system`, `external`) renames the three columns.
- A context file with its own `nodes` and `edges` is drawn as written instead of being derived.

## appspec.components.json

The C4 Component view: components are nodes whose `group` is the container id. Descriptions and classes are in `appspec.node-details.json`.

```json
{
  "nodes": [
    { "id": "orders.api", "label": "Orders API", "group": "orders" },
    { "id": "orders.persistence", "label": "Persistence", "group": "orders" }
  ]
}
```

Relationships between components, and from components to other containers, are inferred from component names (for example "Persistence" takes the SQL relationships, "API" the incoming HTTP ones).

## appspec.code.json

The C4 Code view: classes per container, relationship type, and role, as `{ "ClassName": ["Method", ...] }`.

```json
{
  "classes": {
    "orders": {
      "sql": { "writers": { "OrderRepository": ["Add"] }, "readers": { "OrderRepository": ["Find"] } },
      "http": { "callers": { "CreateOrderHandler": ["Handle"] }, "handlers": { "OrdersController": ["Create"] }, "acl": { "PaymentClient": ["Charge"] } },
      "kafka": { "writers": { "OrderEventsPublisher": ["Publish"] } }
    }
  },
  "cache": [
    { "id": "orders-summary-cache", "container": "orders", "title": "Order summary cache", "key": "orders:{id}",
      "writers": { "OrderCache": ["Set"] }, "readers": { "OrderQueryHandler": ["Handle"] } }
  ]
}
```

- Roles: `writers`/`readers` for Kafka and SQL; `callers`, `handlers`, and `acl` for HTTP. The Code view links writers to readers through the edges in `appspec.containers.json`.
- `flows` (`kafka`, `sql`, `http`) may list described flows in the same shape as `cache`; they are kept for reference and are not drawn.

## appspec.templates.json and appspec.examples.json

Generated by `extract-templates` from the public properties of the C# types named in each Kafka edge's `dataModel`/`label`, plus `templateAliases` and `cacheTypes` from `appspec.sources.json`. Examples can then be edited and saved from the star dialogs.

## appspec.versions.json

The catalog version and each ServiceHost contract version, generated by `sync-versions`; see [Version synchronization](VERSION-SYNCHRONIZATION.md).

## appspec.rules.json

Rules that only make sense for this project. Structural rules (unique ids, valid references, known types, details that belong to an existing node or edge, no secret-like strings) always apply.

| Key | Meaning |
| --- | --- |
| `requiredNodes` | node ids that must exist |
| `requiredRelationshipFields` | edge fields that must be filled (default `id`, `source`, `target`, `type`); any edge or detail field name |
| `nodesWithoutEdges` | placeholder nodes that must not have edges yet |
| `allowIsolated` | nodes allowed to have no edge |
| `requiredEnvironments` | per node type, environment ids whose `http`, `grpc`, and `access` must be filled, e.g. `{ "service": ["local", "production"] }` |
| `placeholderKinds` | node types allowed to have `status: "placeholder"` |
| `requiredDetails` | per edge type, required detail fields, e.g. `{ "redis": ["keys", "cachedValue", "reason"] }` |
| `requireTemplatesFor` | edge types that need a template and an example |
| `brokers` | per edge type, a broker node those edges must not touch, e.g. `{ "kafka": "kafka" }` |

## appspec.sources.json

| Key | Used by | Meaning |
| --- | --- | --- |
| `workspaceRoot` | both | folder holding the service repositories, relative to the repository that owns `configs/` (default `..`) |
| `azureDevOpsProject` | sync-versions | project URL used to list and clone repositories |
| `excludeRepositories` | sync-versions | repositories to skip |
| `repositoryIds` | sync-versions | exact repository → node id, e.g. `{ "AdminPanel.Api": "admin-panel" }` |
| `repositoryPrefixes` | sync-versions | prefix replacement before kebab-casing, e.g. `{ "Providers.": "provider-" }` |
| `excludeDirectories` | extract-templates | folder names skipped while scanning (`bin`, `obj`, `.git`, `node_modules` always are) |
| `serviceHints` | extract-templates | node id → path fragment preferred when several C# types share a name |
| `templateAliases` | extract-templates | edge id → extra C# type names |
| `cacheTypes` | extract-templates | cache edge id → C# types stored in the cache |

## Converting older configs: migrate

Configs written before this format (with `layers`, `relationships`, nested `components`, code `sides`, or context `displayNames`) are not read; the tool asks for:

```powershell
dotnet service-catalog migrate            # keeps a copy of the replaced files in configs/.backup/
dotnet service-catalog migrate --no-backup
```

`migrate` splits each file into the view file, `appspec.node-details.json`, `appspec.edge-details.json`, and `appspec.styles.json`. Nothing that was shown is lost: a Persian node name becomes the English label it was displayed with and is kept as `localName`, and values two views disagree on stay inline. For KnowledgeBase, every view, node, edge, detail, and search result was compared before and after: identical.

## Placeholder values

Use these values until verified information is available:

- `HTTP_ADDRESS_TODO`
- `GRPC_ADDRESS_TODO`
- `ACCESS_NOTE_TODO`

## Security

The files are plain text and their contents may be shown in the UI. Never store:

- passwords, access tokens, or API keys
- private keys or private certificates
- real connection strings
- confidential hosts or IP addresses

`check` reports secret-like values in view files and details files. Run `dotnet service-catalog check` before opening a pull request.
