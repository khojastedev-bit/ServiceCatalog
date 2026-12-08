# Version Synchronization

The catalog records the contract version of every service that has a main ServiceHost, in `configs/appspec.versions.json` of the consumer project (for PaymentApp: KnowledgeBase). Run from that repository:

```powershell
dotnet service-catalog sync-versions
dotnet service-catalog check
```

## Source of truth

The command asks the Azure DevOps project for all repositories. When a repository is not already checked out beside KnowledgeBase, it clones it there. It then reads the active `VersionHelper.GetVersion` from that repository's main `Domain.Contracts` project.

A service stays in `appspec.versions.json` when its repository exists. If the repository cannot be found or cloned, that service is removed. Repositories without a ServiceHost contract version, such as Gateway and AdminPanel.Frontend, are left out.

Do not edit `appspec.versions.json` manually.

## Catalog version rule

All ServiceHost contract versions must use the same major and minor numbers. The catalog version uses those major and minor numbers and the highest ServiceHost patch number. For example, versions `1.0.8`, `1.0.32`, and `1.0.41` produce catalog version `1.0.41`.

The catalog version is independent of the viewer (tool) version.

## Workflow

1. Update the service's `VersionHelper.GetVersion` in its own repository.
2. From KnowledgeBase, run `dotnet service-catalog sync-versions`.
3. Review the change to `configs/appspec.versions.json`, including any service removed because its repository no longer exists.
4. Run `dotnet service-catalog check`.
5. Commit `appspec.versions.json` with the catalog change.

A new ServiceHost repository is discovered automatically. Its catalog id comes from `appspec.sources.json`: an exact `repositoryIds` entry (`AdminPanel.Api` → `admin-panel`), otherwise `repositoryPrefixes` and kebab case (`Providers.Mellat` → `provider-mellat`). Add that service to the catalog before running `check`.

The project URL is `azureDevOpsProject` in `appspec.sources.json`; repositories in `excludeRepositories` and the repository that owns `configs/` are skipped.
