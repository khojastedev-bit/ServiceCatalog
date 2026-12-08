#!/usr/bin/env bash
# Computes the next semantic version from Conventional Commits.
#
#   Base     the highest stable tag <prefix>X.Y.Z, e.g. service-catalog/v1.2.0 (or <Version> in the csproj when there is no tag yet)
#   Bump     from the commits after the base:
#              type!: ... / "BREAKING CHANGE:" footer   -> major
#              feat: ...                                -> minor
#              fix: / perf: / refactor: / revert: ...   -> patch
#              docs: / chore: / style: / test: / build: / ci: -> no release on their own
#   Channel  from the branch:
#              main, master  -> production   X.Y.Z            (only when something releasable changed)
#              develop       -> development  X.Y.Z-dev.N      (every commit; N = commits since the base)
#              anything else -> none         X.Y.Z-<branch>.N (local builds only, never published)
#
# Prints sourceable KEY=VALUE lines: VERSION, TAG, CHANNEL, RELEASE, BUMP, BASE, RANGE.
# Overrides: BRANCH (CI checkouts are often detached), PRODUCTION_BRANCHES, DEVELOPMENT_BRANCHES,
#            TAG_PREFIX (default service-catalog/v: the tool shares its repository with KnowledgeBase, whose tags use knowledge-base/v).
set -euo pipefail

cd "$(git rev-parse --show-toplevel)"
git rev-parse --verify --quiet HEAD > /dev/null || { echo "The repository has no commits yet; commit first." >&2; exit 1; }

PROJECT="${PROJECT:-src/ServiceCatalog/ServiceCatalog.csproj}"
PRODUCTION_BRANCHES="${PRODUCTION_BRANCHES:-main master}"
DEVELOPMENT_BRANCHES="${DEVELOPMENT_BRANCHES:-develop}"
TAG_PREFIX="${TAG_PREFIX:-service-catalog/v}"

branch="${BRANCH:-$(git rev-parse --abbrev-ref HEAD)}"
branch="${branch#refs/heads/}"

in_list() { local item; for item in $2; do [ "$item" = "$1" ] && return 0; done; return 1; }

if in_list "$branch" "$PRODUCTION_BRANCHES"; then channel=production
elif in_list "$branch" "$DEVELOPMENT_BRANCHES"; then channel=development
else channel=none
fi

# Re-running on an already released commit reports that release instead of making a new one.
existing="$(git tag --points-at HEAD --list "${TAG_PREFIX}[0-9]*" --sort=-v:refname | head -n 1)"
if [ -n "$existing" ]; then
  existing_version="${existing#"$TAG_PREFIX"}"
  case "$channel:$existing_version" in
    production:*-*) ;;                      # a dev tag on main does not count as a production release
    development:*-dev.*|production:*)
      printf 'VERSION=%s\nTAG=%s\nCHANNEL=%s\nRELEASE=false\nBUMP=none\nBASE=%s\nRANGE=%s\n' \
        "$existing_version" "$existing" "$channel" "$existing_version" "$existing"
      exit 0 ;;
  esac
fi

# Highest stable tag anywhere in the repository, so develop counts from the last production release
# even before main has been merged back.
last_version="$(git tag --merged HEAD --list "${TAG_PREFIX}[0-9]*.[0-9]*.[0-9]*" --sort=-v:refname | sed "s#^${TAG_PREFIX}##" | grep -E '^[0-9]+\.[0-9]+\.[0-9]+$' | head -n 1 || true)"
last="${last_version:+${TAG_PREFIX}${last_version}}"
if [ -z "$last" ]; then
  base="$(sed -n 's:.*<Version>\([0-9][0-9.]*\)</Version>.*:\1:p' "$PROJECT" | head -n 1)"
  base="${base:-0.1.0}"
  range="HEAD"
  initial=true
else
  base="$last_version"
  range="$last..HEAD"
  initial=false
fi

bump=none
while IFS= read -r -d $'\x1e' message; do
  message="${message#$'\n'}"
  subject="${message%%$'\n'*}"
  if [[ "$subject" =~ ^[a-z]+(\([^\)]*\))?!: ]] || [[ "$message" =~ (^|$'\n')BREAKING[\ -]CHANGE: ]]; then
    bump=major
    break
  elif [[ "$subject" =~ ^feat(\([^\)]*\))?: ]]; then
    bump=minor
  elif [[ "$bump" = none && "$subject" =~ ^(fix|perf|refactor|revert)(\([^\)]*\))?: ]]; then
    bump=patch
  fi
done < <(git log --no-merges --format='%B%x1e' $range)

IFS=. read -r major minor patch <<< "$base"
next() {
  case "$1" in
    major) echo "$((major + 1)).0.0" ;;
    minor) echo "$major.$((minor + 1)).0" ;;
    patch) echo "$major.$minor.$((patch + 1))" ;;
    *)     echo "$major.$minor.$patch" ;;
  esac
}

count="$(git rev-list --count $range)"
if $initial; then stable="$base"; else stable="$(next "$bump")"; fi

case "$channel" in
  production)
    version="$stable"
    if $initial || [ "$bump" != none ]; then release=true; else release=false; fi ;;
  development)
    # Without a releasable commit yet, a dev build still has to sort above the last release.
    if ! $initial && [ "$bump" = none ]; then stable="$(next patch)"; fi
    version="$stable-dev.$count"
    release=true ;;
  *)
    if ! $initial && [ "$bump" = none ]; then stable="$(next patch)"; fi
    slug="$(echo "$branch" | tr '[:upper:]' '[:lower:]' | sed -E 's/[^a-z0-9]+/-/g; s/^-+|-+$//g')"
    version="$stable-${slug:-local}.$count"
    release=false ;;
esac

printf 'VERSION=%s\nTAG=%s%s\nCHANNEL=%s\nRELEASE=%s\nBUMP=%s\nBASE=%s\nRANGE=%s\n' \
  "$version" "$TAG_PREFIX" "$version" "$channel" "$release" "$bump" "$base" "$range"
