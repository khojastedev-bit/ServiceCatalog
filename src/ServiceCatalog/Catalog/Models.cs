using System.Text.Json.Nodes;

namespace ServiceCatalog.Catalog;

// Typed, read-only views of the consumer's configs/appspec.*.json files. Edits are applied to the raw JSON
// documents (see CatalogStore) so that unknown fields and formatting survive a save.

/// <summary>appspec.context.json: the C4 Context level and presentation settings.</summary>
public sealed class AppContextDocument
{
    public string Title { get; set; } = "Service Catalog";
    public SystemDefinition System { get; set; } = new();
    public ContextSections Sections { get; set; } = new();

    /// <summary>Container layers shown as actors (left) and as external systems (right) at Context level.</summary>
    public List<string> ActorLayers { get; set; } = ["client"];
    public List<string> ExternalLayers { get; set; } = ["external"];

    /// <summary>English names used when a node's name is written in Persian.</summary>
    public Dictionary<string, string> DisplayNames { get; set; } = [];
}

public sealed class SystemDefinition
{
    public string Id { get; set; } = "software-system";
    public string Name { get; set; } = "Software System";
    public string? Label { get; set; }
    public string? Description { get; set; }
}

public sealed class ContextSections
{
    public string Actors { get; set; } = "Clients and actors";
    public string System { get; set; } = "System under consideration";
    public string External { get; set; } = "External systems";
}

/// <summary>appspec.containers.json: the C4 Container level — layers (diagram columns), nodes, and relationships.</summary>
public sealed class CatalogDocument
{
    public List<LayerDefinition> Layers { get; set; } = [];

    /// <summary>Styles per node kind (see TypeSet).</summary>
    public Dictionary<string, NodeTypeDefinition> NodeTypes { get; set; } = [];

    /// <summary>Relationship types per via: label, filter text, colour, line (see TypeSet).</summary>
    public Dictionary<string, RelationshipTypeDefinition> RelationshipTypes { get; set; } = [];
    public List<CatalogNode> Nodes { get; set; } = [];
    public List<Relationship> Relationships { get; set; } = [];
}

public sealed class LayerDefinition
{
    public string Id { get; set; } = "";
    public string? Title { get; set; }

    /// <summary>Optional visual emphasis for the column: core, provider, or client.</summary>
    public string? Style { get; set; }
}

/// <summary>appspec.rules.json: project-specific validation used by `service-catalog check`.</summary>
public sealed class RulesDocument
{
    public List<string> RequiredNodes { get; set; } = [];

    /// <summary>Relationship fields that must be filled in app.containers.json. Default: id, from, to, via.</summary>
    public List<string> RequiredRelationshipFields { get; set; } = ["id", "from", "to", "via"];

    /// <summary>Placeholder nodes that must not have relationships yet.</summary>
    public List<string> NodesWithoutEdges { get; set; } = [];

    /// <summary>Nodes allowed to have no relationship at all.</summary>
    public List<string> AllowIsolated { get; set; } = [];

    /// <summary>Environment ids every node of a kind must document, e.g. { "service": ["local", "production"] }.</summary>
    public Dictionary<string, List<string>> RequiredEnvironments { get; set; } = [];

    /// <summary>Kinds allowed to have status "placeholder".</summary>
    public List<string> PlaceholderKinds { get; set; } = [];

    /// <summary>Relationship details required per type, e.g. { "redis": ["keys", "cachedValue", "reason"] }.</summary>
    public Dictionary<string, List<string>> RequiredDetails { get; set; } = [];

    /// <summary>Relationship types that need an object template and an editable example.</summary>
    public List<string> RequireTemplatesFor { get; set; } = [];

    /// <summary>Broker nodes that relationships of a type must not touch, e.g. { "kafka": "kafka" }.</summary>
    public Dictionary<string, string> Brokers { get; set; } = [];
}

/// <summary>appspec.sources.json: where the documented code lives, for sync-versions and extract-templates.</summary>
public sealed class SourcesDocument
{
    /// <summary>Folder holding the service repositories, relative to the repository that owns configs/. Default "..".</summary>
    public string WorkspaceRoot { get; set; } = "..";

    /// <summary>Azure DevOps project URL used to list (and clone) repositories.</summary>
    public string? AzureDevOpsProject { get; set; }
    public List<string> ExcludeRepositories { get; set; } = [];

    /// <summary>Exact repository → node id mappings, e.g. { "AdminPanel.Api": "admin-panel" }.</summary>
    public Dictionary<string, string> RepositoryIds { get; set; } = [];

    /// <summary>Repository name prefixes replaced before kebab-casing, e.g. { "Providers.": "provider-" }.</summary>
    public Dictionary<string, string> RepositoryPrefixes { get; set; } = [];

    /// <summary>Directory names skipped when scanning C# sources (bin, obj, .git, node_modules are always skipped).</summary>
    public List<string> ExcludeDirectories { get; set; } = [];

    /// <summary>Node id → path fragment preferred when several C# types share a name.</summary>
    public Dictionary<string, string> ServiceHints { get; set; } = [];

    /// <summary>Relationship id → C# type names to document, in addition to names found in dataModel/channel.</summary>
    public Dictionary<string, List<string>> TemplateAliases { get; set; } = [];

    /// <summary>Cache relationship id → C# types stored in the cache.</summary>
    public Dictionary<string, List<string>> CacheTypes { get; set; } = [];
}

public sealed class CatalogNode
{
    public string Id { get; set; } = "";
    public string? Name { get; set; }
    public string? Layer { get; set; }
    public string? Kind { get; set; }
    public string? Status { get; set; }
    public string? Description { get; set; }
    public List<EnvironmentAccess>? Environments { get; set; }

    /// <summary>Topic a consumer entry reads. Stored in node details.</summary>
    public string? Topic { get; set; }

    /// <summary>Consumer group of a consumer entry. Stored in node details as "group".</summary>
    [System.Text.Json.Serialization.JsonPropertyName("group")]
    public string? ConsumerGroup { get; set; }
}

public sealed class EnvironmentAccess
{
    public string? Id { get; set; }
    public string? Name { get; set; }
    public string? Http { get; set; }
    public string? Grpc { get; set; }
    public string? Access { get; set; }
}

public sealed class Relationship
{
    public string Id { get; set; } = "";
    public string From { get; set; } = "";
    public string To { get; set; } = "";
    public string? Via { get; set; }
    public string? Role { get; set; }
    public string? Channel { get; set; }
    public string? Condition { get; set; }
    public string? DataModel { get; set; }
    public string? Delivery { get; set; }
    public Dictionary<string, string?>? Details { get; set; }
}

public sealed class ArchitectureDocument
{
    public Dictionary<string, ContainerDefinition> Containers { get; set; } = [];
}

public sealed class ContainerDefinition
{
    public List<ComponentDefinition> Components { get; set; } = [];
}

public sealed class ComponentDefinition
{
    public string Id { get; set; } = "";
    public string? Name { get; set; }
    public string? Description { get; set; }
    public List<Participant>? Classes { get; set; }
}

public sealed class Participant
{
    public string Name { get; set; } = "";
    public List<string>? Methods { get; set; }
}

public sealed class CodeFlowsDocument
{
    public List<CacheFlow> Redis { get; set; } = [];

    // sides[containerId][via][role] = participants, e.g. sides["gateway"]["http"]["callers"].
    public Dictionary<string, Dictionary<string, Dictionary<string, List<Participant>>>> Sides { get; set; } = [];
    public List<CacheFlow> Kafka { get; set; } = [];
    public List<CacheFlow> Sql { get; set; } = [];
    public List<CacheFlow> Http { get; set; } = [];
}

public sealed class CacheFlow
{
    public string Id { get; set; } = "";
    public string? ContainerId { get; set; }
    public string? Title { get; set; }
    public string? Channel { get; set; }
    public List<Participant> Writers { get; set; } = [];
    public List<Participant> Readers { get; set; } = [];
}

public sealed class TemplatesDocument
{
    public string? GeneratedFrom { get; set; }
    public Dictionary<string, List<TypeTemplate>> Relationships { get; set; } = [];
}

public sealed class TypeTemplate
{
    public string Name { get; set; } = "";
    public string? Source { get; set; }
    public List<TemplateProperty> Properties { get; set; } = [];
}

public sealed class TemplateProperty
{
    public string Name { get; set; } = "";
    public string Type { get; set; } = "";
}

public sealed class ExamplesDocument
{
    public string? GeneratedFrom { get; set; }
    public Dictionary<string, List<JsonExample>> Relationships { get; set; } = [];
}

public sealed class JsonExample
{
    public string? FileName { get; set; }
    public string? Type { get; set; }
    public JsonNode? Sample { get; set; }
}

public sealed class VersionsDocument
{
    public string? Version { get; set; }
    public Dictionary<string, string> ServiceHostVersions { get; set; } = [];
}
