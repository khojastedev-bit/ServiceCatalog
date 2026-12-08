# Prerequisites

## Using the tool

- .NET 10 SDK (or runtime) on Windows, Linux, or macOS; the tool rolls forward to newer major versions
- A current browser (Edge, Chrome, Firefox)
- Access to nuget.org to install or restore the tool
- Write access to the KnowledgeBase `configs` folder to save changes

Node.js and Electron are **not** required. The UI is served only on `127.0.0.1` and does not connect to Kafka, Redis, SQL, or any real service.

`sync-versions` additionally needs Git and Windows credentials that can read the Azure DevOps project set in `appspec.sources.json`.

## Developing and packing

- .NET 10 SDK
- A KnowledgeBase checkout next to this repository (`../KnowledgeBase/configs`), or any configs folder passed with `--config`
