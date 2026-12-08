# Runbook

## Starting

```powershell
dotnet tool restore
dotnet service-catalog              # or: dotnet service-catalog --config <dir>
```

The command prints the local address and opens the browser; keep the terminal open while you work and stop it with Ctrl+C. Use `--port <n>` for a fixed address and `--no-browser` to open it yourself.

Development (from this repository): `dotnet run --project src/ServiceCatalog -- --config ../KnowledgeBase/configs`.

## Health check

- The title shows the catalog version and node/relationship counts.
- Selecting a service shows its relationships and the Relationships panel.
- The environment star opens the modal.
- Reload finishes without an error.
- `dotnet service-catalog check` exits with code 0.

## Rollback

The data is under version control in KnowledgeBase. Undo a bad edit with `git checkout -- configs/<file>` or by reverting the commit. To roll back the viewer, pin the previous version in KnowledgeBase's `.config/dotnet-tools.json` and run `dotnet tool restore`.

## Troubleshooting

### "No configs folder with appspec.containers.json was found"

Run the command inside the KnowledgeBase repository, or pass `--config <path to configs>`.

### `dotnet tool restore` cannot find the package

- Check that nuget.org is enabled in the consumer project's package sources, and that you can reach it.
- Check that the version in `.config/dotnet-tools.json` has been published.

### The browser does not open, or the page does not load

- Open the address printed in the terminal yourself.
- Make sure the terminal running `dotnet service-catalog` is still open; closing it stops the server.
- If a fixed `--port` is taken, choose another port or omit `--port`.
- "Reconnecting" in the page means the server stopped; start it again and reload the page.

### The tool does not start

- Install the .NET 10 SDK or runtime (`dotnet --list-runtimes` must show `Microsoft.AspNetCore.App 10.x` or newer).

### "Catalog loading failed" or "Reload failed"

- Run `dotnet service-catalog check`, or validate the edited JSON.
- Fix missing commas, quotes, and braces, or restore the file from git.

### "Save failed"

- Check write access to the configs folder, and make sure the file is not read-only.

### A relationship is not shown

- `from` and `to` must be ids of existing nodes.
- Set the relationship filter to All.
- Select the related node first.
- `via` must be one of `kafka|redis|sql|http`.

## Escalation

When reporting a problem, include the tool version (`dotnet tool list`), the catalog version shown in the title, exact reproduction steps, the full error text, and the `check` output. Do not send secrets.
