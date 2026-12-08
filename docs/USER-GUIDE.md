# User Guide

## Starting

From the KnowledgeBase repository:

```powershell
dotnet tool restore
dotnet service-catalog
```

The catalog opens in your browser. Keep the terminal open while you work; Ctrl+C stops it.

Then:

1. If the project has **more than one documentation set** (files in `configs/` plus one or more `configs/<name>/` folders), the first screen lists those documents. Open one to see its views; use **Back** to return to the list. With a single document, this step is skipped.
2. Pick a view. The buttons come from the files of the open document: Context, Container, Component, and Code when their files exist, plus one button per custom `appspec.<name>.json` file.
3. Click a node to see its relationships. They are drawn as curved edges, coloured by type; an edge that would cross another node is routed around it.
4. Use the relationship-type filters (Kafka, SQL, HTTP, Redis, or types defined in `appspec.styles.json`) to narrow the relationships.

`dotnet service-catalog --doc <name>` opens a named document directly. Use **AI prompt** in the toolbar (or on a document card) to open a modal with the prompt to paste into a coding agent so it fills the sample configs from the codebase. After `init`, the same prompt also opens as a local page; `dotnet service-catalog prompt` opens it again from the CLI.

## Search

Press Shift twice, or use the Search box. Choose Context, Container, Component, or Code to limit the search. With no level selected, all four levels are searched. Nodes and relationships appear in the panel at the bottom. Choose a result to open it as if it had been clicked. Minimize collapses the panel, and Hide closes it. Press Shift twice to open it again.

Click the middle mouse button on a node or relationship to center it and zoom to the maximum. A middle click on empty diagram space does the same for the active element. Click the middle button again to return to the previous zoom and position.

## Editing

Select a node, relationship, component, or class. The editable fields appear under **Edit configuration** in the left panel. **Save** writes the change directly to the matching JSON file in the KnowledgeBase `configs` folder, so the change shows up in `git diff` and goes through a normal pull request.

- Nodes and relationships: `appspec.containers.json`
- Components: `appspec.components.json`
- Code view classes and methods: `appspec.code.json`
- Kafka message or Redis value examples: `appspec.examples.json`

Ids cannot be edited from the UI, so relationship references stay intact.

## Reload

The **Reload** button in the bottom-right corner reads the config files again. Use it after editing a JSON file directly, or after `git pull`; there is no need to close the app.

## Stars

- Star next to a node: HTTP and gRPC addresses and the access note for each environment
- Star next to a Kafka/Redis relationship: a JSON example you can copy and edit

Use **Save JSON** to store an edited example.

## Notes

- Run `dotnet service-catalog check` before opening a pull request.
- Do not enter real passwords, tokens, private keys, or connection strings.
- Some items are generated for the current view (for example, merged Context edges). For those, the app says there is no source file to save to.

## Branding

The page shows the Charisma logo (`wwwroot/images/charisma-logo.svg`, taken from auth.charisma.ir) next to the title, on the loading screen, and as the browser tab icon.
