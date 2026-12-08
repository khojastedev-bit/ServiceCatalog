# Service Catalog Documentation

- [Prerequisites](PREREQUISITES.md): requirements for users and developers
- [User guide](USER-GUIDE.md): working with the diagram, editing, and Reload
- [Configuration](CONFIGURATION.md): JSON file structure and security rules
- [Development](DEVELOPMENT.md): running locally, project layout, and validation
- [Version synchronization](VERSION-SYNCHRONIZATION.md): synchronizing ServiceHost and catalog versions
- [Versioning](VERSIONING.md): Conventional Commits, semver, production and development channels, tags
- [Build and release](BUILD-AND-RELEASE.md): the Dockerfile that packs, publishes, and tags
- [Runbook](RUNBOOK.md): routine operations, common errors, and recovery

## Project layout

```text
ServiceCatalog/
├── Dockerfile                 version → pack → publish → tag
├── scripts/                   version.sh, changelog.sh, release.sh
├── .githooks/commit-msg       Conventional Commits check
├── docs/
└── src/ServiceCatalog/
    ├── Program.cs            command dispatch (view, check, sync-versions, extract-templates)
    ├── Cli/                  local web host, configs lookup, check, sync-versions, extract-templates, init
    ├── Catalog/              facet models, load/save (CatalogStore), display text, editors
    ├── Graph/                C4 view building, search index, scene, curved edge routing
    ├── Components/
    │   ├── Pages/Catalog.razor   toolbar, detail panel, search panel, dialogs
    │   └── GraphCanvas.razor     SVG diagram
    └── wwwroot/
        ├── app.css           layout and diagram styles
        └── js/catalog.js     pan/zoom, middle-click focus, double-Shift, clipboard
```

`bin/`, `obj/`, and `nupkgs/` are generated output.
