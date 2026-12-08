#!/usr/bin/env bash
# Packs, publishes, and tags a release of the ServiceCatalog tool.
#
#   scripts/release.sh pack    [out]   compute the version and pack into <out> (default: nupkgs)
#   scripts/release.sh publish [out]   pack (if needed), push to the feed, tag the commit vX.Y.Z[-dev.N], push the tag
#
# The version comes from scripts/version.sh (Conventional Commits + branch channel).
# Secrets are read from files (Docker BuildKit secrets) or the environment:
#   NUGET_API_KEY   /run/secrets/nuget_api_key   required for publish
#   GIT_TOKEN       /run/secrets/git_token       optional; Azure DevOps PAT used to push the tag
# Settings: NUGET_SOURCE (default: the Payment-Nuget feed; set it for another feed), GIT_REMOTE (default: origin).
set -euo pipefail

cd "$(git rev-parse --show-toplevel)"

mode="${1:-pack}"
out="${2:-nupkgs}"
project="src/ServiceCatalog/ServiceCatalog.csproj"
NUGET_SOURCE="${NUGET_SOURCE:-https://api.nuget.org/v3/index.json}"
GIT_REMOTE="${GIT_REMOTE:-origin}"

secret() {
  local name="$1" file="/run/secrets/$2"
  if [ -n "${!name:-}" ]; then printf '%s' "${!name}"
  elif [ -s "$file" ]; then tr -d '\r\n' < "$file"
  fi
}

mkdir -p "$out"
bash scripts/version.sh > "$out/version.env"
. "$out/version.env"
echo "version $VERSION (channel: $CHANNEL, bump: $BUMP, base: $BASE, release: $RELEASE)"

package="$out/ServiceCatalog.$VERSION.nupkg"
dotnet pack "$project" -c Release -o "$out" \
  -p:Version="$VERSION" \
  -p:SourceRevisionId="$(git rev-parse --short HEAD)" \
  -p:RepositoryCommit="$(git rev-parse HEAD)"

[ "$mode" = publish ] || exit 0

if [ "$RELEASE" != true ]; then
  case "$CHANNEL" in
    none) echo "Branch is neither a production nor a development branch; nothing is published." ;;
    *)    echo "No releasable commits (feat, fix, perf, refactor, revert, or breaking) since $BASE; nothing is published." ;;
  esac
  exit 0
fi

api_key="$(secret NUGET_API_KEY nuget_api_key)"
[ -n "$api_key" ] || { echo "NUGET_API_KEY is required to publish (env var or BuildKit secret nuget_api_key)." >&2; exit 1; }
dotnet nuget push "$package" --source "$NUGET_SOURCE" --api-key "$api_key" --skip-duplicate

notes="$(bash scripts/changelog.sh "$RANGE")"
git -c user.name="${GIT_AUTHOR_NAME:-release-bot}" -c user.email="${GIT_AUTHOR_EMAIL:-release-bot@localhost}" \
  tag -a "$TAG" -m "$TAG ($CHANNEL)" -m "$notes"
echo "tagged $TAG"

token="$(secret GIT_TOKEN git_token)"
if [ -n "$token" ]; then
  auth="$(printf 'x-access-token:%s' "$token" | base64 | tr -d '\n')"
  git -c http.extraheader="AUTHORIZATION: Basic $auth" push "$GIT_REMOTE" "$TAG"
  echo "pushed $TAG to $GIT_REMOTE"
else
  echo "GIT_TOKEN not set: the tag exists only in this checkout. Push it with: git push $GIT_REMOTE $TAG"
fi
