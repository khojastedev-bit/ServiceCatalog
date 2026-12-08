# Development

## Setup

The UI needs data to show. Point it at a KnowledgeBase checkout, normally next to this repository:

```powershell
dotnet run --project src/ServiceCatalog -- --config ../KnowledgeBase/configs
dotnet run --project src/ServiceCatalog -- check --config ../KnowledgeBase/configs
```

`dotnet watch --project src/ServiceCatalog -- --config ../KnowledgeBase/configs` reloads on code changes.

Saving in the UI writes to the folder passed with `--config`. To experiment without touching KnowledgeBase, copy its `configs` folder somewhere else and point `--config` there.

## How it works

- `Program.cs` parses the command line. `view` starts Kestrel on `127.0.0.1` (a free port unless `--port` is given) and opens the browser.
- `CatalogStore` reads the configs folder. Edits are applied to the **raw JSON** (`System.Text.Json.Nodes`) so unknown fields survive. Files are written with two-space indentation and a trailing newline, the same format as the earlier JavaScript tool. Generated files round-trip byte for byte; hand-formatted files are normalized on their first save.
- `DisplayText` replaces Persian text with English fallbacks for display only. Files keep their original text.
- `ViewBuilder` builds the Context, Container, Component, and Code views with fixed positions. `GraphScene` decides what is visible for the current focus and filter, and `EdgeRouter` turns the visible edges into curved SVG paths.
- The browser keeps only what must run there: pan/zoom of the SVG, middle-click focus, the double-Shift shortcut, and clipboard access (`wwwroot/js/catalog.js`).

## Config location

| Component | Resolution order |
| --- | --- |
| All commands | `--config <dir>`, then the nearest folder (or `configs` subfolder) with `appspec.containers.json`, walking up from the current directory |
| `sync-versions`, `extract-templates` | `workspaceRoot` from `appspec.sources.json`, relative to the repository that owns `configs/` (default: its parent folder) |

`extract-templates` always skips `bin`, `obj`, `.git`, `node_modules`, and the repository that owns `configs/`; further folders come from `excludeDirectories` in `appspec.sources.json`.

## Change rules

- Never commit catalog data or project-specific values to this repository; they belong in the consumer's `configs/` (`appspec.rules.json`, `appspec.sources.json`, ...).
- Commit messages follow Conventional Commits; run `git config core.hooksPath .githooks` once. See [Versioning](VERSIONING.md).
- When the config schema changes, update `CatalogChecker`, the models in `Catalog/Models.cs`, [Configuration](CONFIGURATION.md), and the KnowledgeBase data in the same release. Bump the tool version so KnowledgeBase can adopt both together.
- Check Context, Container, Component, and Code behavior separately, with and without a selection.
- Test a packed tool before releasing (see [Build and release](BUILD-AND-RELEASE.md)); `dotnet run` serves static files differently from an installed tool.
