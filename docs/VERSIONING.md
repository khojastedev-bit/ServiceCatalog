# Versioning

Releases follow [Semantic Versioning](https://semver.org). The version is **computed from commit messages** written in [Conventional Commits](https://www.conventionalcommits.org), so nobody edits a version number by hand. Each published version is also a git tag on the commit it was built from.

## Commit messages

```text
<type>[(scope)][!]: <description>

[body]

[BREAKING CHANGE: <what breaks and how to migrate>]
```

| Type | Use for | Release |
| --- | --- | --- |
| `feat` | a new feature | **minor** |
| `fix` | a bug fix | patch |
| `perf` | a performance improvement | patch |
| `refactor` | a code change with the same behaviour | patch |
| `revert` | reverting an earlier commit | patch |
| `docs` | documentation only | none |
| `chore` | maintenance, dependencies | none |
| `style`, `test`, `build`, `ci` | formatting, tests, build, pipelines | none |
| any type with `!`, or a `BREAKING CHANGE:` footer | an incompatible change | **major** |

The highest bump among the commits since the last production release wins. Commits that release nothing on their own (`docs`, `chore`, ...) are still included in the next release and its notes.

Examples:

```text
feat(diagram): route edges around nodes
fix(editor): keep the selection after renaming a class
docs: describe appspec.rules.json
feat!: read configs/ facets instead of config/
```

Enable the commit-message check once per clone:

```powershell
git config core.hooksPath .githooks
```

## Where the tool lives

The tool has its own repository, https://github.com/khojastedev-bit/ServiceCatalog. Production releases use `main`; optional development releases use `develop`. Consumer projects keep their catalog data separately.

## Channels

| Branch | Channel | Version | Published |
| --- | --- | --- | --- |
| `main` (or `master`) | production | `X.Y.Z` | when a releasable commit (feat, fix, perf, refactor, revert, breaking) arrived since the last release |
| `develop` | development | `X.Y.Z-dev.N` | on every commit |
| anything else | none | `X.Y.Z-<branch>.N` | never (local builds only) |

- `X.Y.Z` is the last production version (the highest `service-catalog/vX.Y.Z` tag) bumped by the commits since it. On `develop` without a releasable commit yet, the patch is bumped so the build still sorts above the last release.
- `N` is the number of commits since the last production tag, so development builds always increase.
- SemVer orders `3.1.0-dev.12` before `3.1.0`; NuGet clients only pick development builds when asked (`--prerelease` or an explicit version).
- Before the first tag exists, the first release takes `<Version>` from the csproj (`1.1.0`).

## Tags

Every published version is tagged `service-catalog/vX.Y.Z` (production) or `service-catalog/vX.Y.Z-dev.N` (development) on its commit. Only stable tags reachable from the current commit are used as a version base. Set `TAG_PREFIX` to change the prefix. The tag annotation holds the release notes grouped by type. Re-running a release on an already tagged commit publishes nothing.

```powershell
git tag --list "service-catalog/v*" --sort=-v:refname   # releases, newest first
git show service-catalog/v1.0.0                         # release notes of one version
bash scripts/version.sh                 # what the next release from this branch would be
```

## Consuming a channel

```powershell
dotnet tool update servicecatalog --local                          # latest production version
dotnet tool update servicecatalog --local --prerelease             # latest development build
dotnet tool update servicecatalog --local --version 3.1.0-dev.12   # a specific build
```

The version a project uses is pinned in its `.config/dotnet-tools.json`.

## Scripts

| Script | Purpose |
| --- | --- |
| `scripts/version.sh` | prints `VERSION`, `TAG`, `CHANNEL`, `RELEASE`, `BUMP`, `BASE`, `RANGE` for the current branch |
| `scripts/changelog.sh <range>` | release notes for a commit range, grouped by type |
| `scripts/release.sh pack [out]` | packs the computed version into `out` |
| `scripts/release.sh publish [out]` | packs, pushes to the feed, tags the commit, pushes the tag |

The [Dockerfile](../Dockerfile) runs these scripts; see [Build and release](BUILD-AND-RELEASE.md).
