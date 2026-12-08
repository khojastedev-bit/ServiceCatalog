# Build and Release

The release artifact is the NuGet package `ServiceCatalog`, a .NET tool (about 3 MB) with the web app, its static files, and the maintenance commands. No catalog data is packed. Versions, channels, and tags are described in [Versioning](VERSIONING.md).

## Releasing with GitHub Actions

Pushes to `main` and `develop`, pull requests, and manual workflow runs build a NuGet package with the .NET 10 SDK. Download the `nuget-package` artifact from the Actions run.

To enable publication, create a Trusted Publishing policy in the nuget.org account `mkhojaste84`:

| Field | Value |
| --- | --- |
| Policy Name | `ServiceCatalog-GitHub` |
| Package Owner | `mkhojaste84` |
| CI/CD Provider | `GitHub Actions` |
| Repository Owner | `khojastedev-bit` |
| Repository | `ServiceCatalog` |
| Workflow File | `release.yml` (file name only) |
| Environment | Leave empty; the workflow does not use an environment |

If scopes are shown, allow publishing new packages and new versions, restricted to the package pattern `ServiceCatalog`. Save the policy, then run **Build and release** manually on `main` from the GitHub Actions page. The publish job requests an OIDC token and exchanges it using `NuGet/login@v1` for a temporary NuGet API key. No `NUGET_API_KEY` repository secret is required. Without a matching policy, authentication fails; the package remains available as a build artifact.

The workflow publishes release branches to nuget.org and uses its GitHub token to push the release tag after a successful NuGet push. The first release is `1.1.0`; subsequent versions come from Conventional Commits.

## Releasing with Docker

The [Dockerfile](../Dockerfile) computes the version from the commits, packs, pushes to nuget.org (`NUGET_SOURCE` overrides the destination), and tags the commit. The build context must contain `.git` with full history and all tags. In CI, check out with full depth (`fetch-depth: 0` in GitHub Actions) and fetch tags.

Package only, written to `./nupkgs` together with `version.env`:

```powershell
docker build --target artifacts --output type=local,dest=nupkgs .
```

Release:

```powershell
$env:NUGET_API_KEY = "<feed api key>"     # from a secret store, never committed
$env:GIT_TOKEN = "<GitHub token with repository contents write access>"   # optional: pushes the tag
docker build --target publish `
  --secret id=nuget_api_key,env=NUGET_API_KEY `
  --secret id=git_token,env=GIT_TOKEN `
  --build-arg BRANCH=$(git rev-parse --abbrev-ref HEAD) `
  --build-arg RELEASE_COMMIT=$(git rev-parse HEAD) `
  --no-cache-filter publish .
```

- Secrets are BuildKit secret mounts: they do not end up in image layers or the build history.
- `BRANCH` decides the channel (`main` → production, `develop` → development). Pass it explicitly in CI, where the checkout is detached.
- `RELEASE_COMMIT` and `--no-cache-filter publish` make sure the publish step runs for every commit.
- Without `GIT_TOKEN` the package is published and the log prints the `git push origin <tag>` command to run.
- On `main`, a range of only `docs`/`chore`/... commits publishes nothing and says so.
- `NUGET_SOURCE` and `GIT_REMOTE` can be overridden with `--build-arg`.

In a pipeline, run the release build for pushes to `main` and `develop`, with `NUGET_API_KEY` and `GIT_TOKEN` as secret variables.

## Releasing without Docker

The same scripts run in any bash with git and the .NET 10 SDK (Git Bash on Windows works):

```bash
bash scripts/version.sh                    # preview the next version
bash scripts/release.sh pack nupkgs        # pack only
NUGET_API_KEY=... GIT_TOKEN=... bash scripts/release.sh publish nupkgs
```

## Trying a build in a consumer project

```powershell
bash scripts/release.sh pack nupkgs
cd ../KnowledgeBase
dotnet tool update servicecatalog --local --version <version> --add-source ../ServiceCatalog/nupkgs
dotnet service-catalog check
dotnet service-catalog
```

## Release checklist

1. Commit messages since the last release follow Conventional Commits (the `commit-msg` hook enforces it).
2. `check` passes against the KnowledgeBase configs.
3. In the installed tool: the four views render, selecting a node draws its curved relationships, Save and Reload work, and the environment and JSON example dialogs open.
4. Config schema changes ship as a breaking change (`feat!:` or a `BREAKING CHANGE:` footer), together with the matching KnowledgeBase update.
5. After publishing, consumer projects bump `.config/dotnet-tools.json`.
