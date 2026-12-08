# syntax=docker/dockerfile:1.7
#
# Builds and releases the ServiceCatalog .NET tool. The version is computed from Conventional
# Commits (scripts/version.sh): main/master -> production X.Y.Z, develop -> development X.Y.Z-dev.N.
# The build context must include .git with full history and tags (CI: fetch-depth 0, fetch tags).
#
# Package only (writes the .nupkg and version.env into ./nupkgs):
#   docker build --target artifacts --output type=local,dest=nupkgs .
#
# Release (push to the feed, tag the commit, push the tag):
#   docker build --target publish \
#     --secret id=nuget_api_key,env=NUGET_API_KEY \
#     --secret id=git_token,env=GIT_TOKEN \
#     --build-arg BRANCH=$(git rev-parse --abbrev-ref HEAD) \
#     --build-arg RELEASE_COMMIT=$(git rev-parse HEAD) \
#     --no-cache-filter publish .
#
# Secrets never become image layers or build args. GIT_TOKEN is optional: without it the tag is created
# in the build only and the log prints the command to push it.

ARG DOTNET_SDK=mcr.microsoft.com/dotnet/sdk:10.0

FROM ${DOTNET_SDK} AS source
WORKDIR /src
# Restore first so dependency layers are cached between commits.
COPY src/ServiceCatalog/ServiceCatalog.csproj src/ServiceCatalog/
RUN dotnet restore src/ServiceCatalog/ServiceCatalog.csproj
COPY . .
RUN git config --global --add safe.directory /src

FROM source AS pack
# CI checkouts are usually detached; pass the branch so the channel is right.
ARG BRANCH=""
# The tool shares its repository with KnowledgeBase: its tags carry a prefix, and its release branches can be named.
ARG TAG_PREFIX=service-catalog/v
ARG PRODUCTION_BRANCHES="main master"
ARG DEVELOPMENT_BRANCHES=develop
ENV BRANCH=${BRANCH} TAG_PREFIX=${TAG_PREFIX} PRODUCTION_BRANCHES=${PRODUCTION_BRANCHES} DEVELOPMENT_BRANCHES=${DEVELOPMENT_BRANCHES}
RUN bash scripts/release.sh pack /artifacts && cat /artifacts/version.env

FROM scratch AS artifacts
COPY --from=pack /artifacts/ /

FROM pack AS publish
ARG NUGET_SOURCE=https://api.nuget.org/v3/index.json
ARG GIT_REMOTE=origin
# Changes per commit so the publish step is never served from cache.
ARG RELEASE_COMMIT=""
RUN --mount=type=secret,id=nuget_api_key,required=true \
    --mount=type=secret,id=git_token \
    echo "releasing ${RELEASE_COMMIT}" && \
    NUGET_SOURCE="${NUGET_SOURCE}" GIT_REMOTE="${GIT_REMOTE}" bash scripts/release.sh publish /artifacts
