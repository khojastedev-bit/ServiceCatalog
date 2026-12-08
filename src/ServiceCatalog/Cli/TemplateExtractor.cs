using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ServiceCatalog.Catalog;

namespace ServiceCatalog.Cli;

/// <summary>
/// Regenerates appspec.templates.json and appspec.examples.json from the public properties of the C# Kafka events
/// and Redis values in the service repositories (appspec.sources.json: workspaceRoot, serviceHints, templateAliases, cacheTypes).
/// </summary>
public static class TemplateExtractor
{
    // ECMAScript semantics keep \w and \b ASCII-only, matching the original JavaScript extractor.
    private const RegexOptions Js = RegexOptions.ECMAScript;

    private static readonly string[] AlwaysIgnored = ["bin", "obj", "node_modules", ".git"];
    private static readonly HashSet<string> Primitives =
        ["string", "int", "long", "decimal", "bool", "byte", "short", "double", "float", "Guid", "DateTime", "DateTimeOffset", "DateOnly", "TimeOnly", "object"];

    private static readonly Regex Declaration = new(@"(?:public|internal)\s+(?:sealed\s+|abstract\s+|static\s+|partial\s+)*(class|record|struct)\s+(\w+)(?:\s*<[^>]+>)?(?:\s*\(([^)]*)\))?", Js);
    private static readonly Regex Property = new(@"public\s+(?:required\s+|override\s+|virtual\s+|new\s+)*(?!static\b)([\w.<>,?\[\]\s]+?)\s+(\w+)\s*\{\s*get\b", Js);
    private static readonly Regex TypeName = new(@"\b[A-Z][A-Za-z0-9_]*\b", Js);
    private static readonly Regex ModelName = new(@"\b[A-Z][A-Za-z0-9_]{2,}\b", Js);

    public static int Run(string configDir)
    {
        var sources = ConfigFiles.ReadOptional<SourcesDocument>(configDir, ConfigFiles.Sources);
        var repoRoot = ConfigLocator.WorkspaceRoot(configDir, sources);
        var knowledgeBase = Directory.GetParent(configDir)!.FullName;
        var ignored = AlwaysIgnored.Concat(sources.ExcludeDirectories).ToHashSet();
        // Raw (not display-normalized) relationships: type names are found in their dataModel and channel.
        var catalog = SpecFormat.Read(configDir).Catalog;

        var byName = new Dictionary<string, List<TypeTemplate>>();
        foreach (var file in Walk(repoRoot, knowledgeBase, ignored))
        {
            string source;
            try { source = File.ReadAllText(file); } catch (IOException) { continue; }
            foreach (var type in ParseFile(source))
            {
                type.Source = Path.GetRelativePath(repoRoot, file);
                if (!byName.TryGetValue(type.Name, out var list)) byName[type.Name] = list = [];
                list.Add(type);
            }
        }

        var relationships = new Dictionary<string, List<TypeTemplate>>();
        foreach (var relationship in catalog.Relationships)
        {
            var hint = sources.ServiceHints.GetValueOrDefault(relationship.From) ?? sources.ServiceHints.GetValueOrDefault(relationship.To);
            if (relationship.Via == "kafka")
            {
                var discovered = ModelName.Matches($"{relationship.DataModel} {relationship.Channel}")
                    .Select(m => m.Value)
                    .Where(byName.ContainsKey);
                var names = (sources.TemplateAliases.GetValueOrDefault(relationship.Id) ?? []).Concat(discovered).Distinct().ToList();
                var templates = Expand(byName, names, hint);
                if (templates.Count > 0) relationships[relationship.Id] = templates;
            }
            if (relationship.Via == "redis")
            {
                var templates = Expand(byName, sources.CacheTypes.GetValueOrDefault(relationship.Id) ?? [], hint);
                var keys = relationship.Details?.GetValueOrDefault("keys") ?? "";
                if (keys.Contains("batch_number_generator"))
                {
                    templates.Add(new TypeTemplate { Name = "BatchNumber", Source = "Redis StringIncrementAsync", Properties = [new() { Name = "value", Type = "long" }] });
                }
                if (keys.Contains("RedLock") || (relationship.Channel ?? "").Contains("RedLock"))
                {
                    templates.Add(new TypeTemplate
                    {
                        Name = "DistributedLock",
                        Source = "RedLock.net",
                        Properties = [new() { Name = "resource", Type = "string" }, new() { Name = "lockId", Type = "string" }, new() { Name = "expiry", Type = "TimeSpan" }],
                    });
                }
                if (templates.Count > 0) relationships[relationship.Id] = templates;
            }
        }

        File.WriteAllText(Path.Combine(configDir, ConfigFiles.Templates), CatalogJson.Format(new TemplatesDocument
        {
            GeneratedFrom = "C# public properties of Kafka events and Redis cached values",
            Relationships = relationships,
        }));

        var examples = new JsonObject();
        foreach (var (relationshipId, templates) in relationships)
        {
            var templateMap = new Dictionary<string, TypeTemplate>();
            foreach (var template in templates) templateMap[template.Name] = template;
            examples[relationshipId] = new JsonArray(templates.Select(template => (JsonNode?)new JsonObject
            {
                ["fileName"] = $"{template.Name}.json",
                ["type"] = template.Name,
                ["sample"] = SampleObject(template, templateMap, 0),
            }).ToArray());
        }
        File.WriteAllText(Path.Combine(configDir, ConfigFiles.Examples), CatalogJson.Format(new JsonObject
        {
            ["generatedFrom"] = "Editable semantic JSON examples",
            ["relationships"] = examples,
        }));

        var kafka = catalog.Relationships.Count(r => r.Via == "kafka");
        var redis = catalog.Relationships.Count(r => r.Via == "redis");
        Console.WriteLine($"templates: {relationships.Count} relationships ({kafka} kafka, {redis} redis)");
        return 0;
    }

    private static IEnumerable<string> Walk(string dir, string knowledgeBase, HashSet<string> ignored)
    {
        foreach (var entry in new DirectoryInfo(dir).EnumerateFileSystemInfos())
        {
            if (ignored.Contains(entry.Name)) continue;
            if (entry is DirectoryInfo directory)
            {
                if (string.Equals(directory.FullName, knowledgeBase, StringComparison.OrdinalIgnoreCase)) continue;
                foreach (var file in Walk(directory.FullName, knowledgeBase, ignored)) yield return file;
            }
            else if (entry.Name.EndsWith(".cs", StringComparison.Ordinal) && !entry.Name.EndsWith(".g.cs", StringComparison.Ordinal))
            {
                yield return entry.FullName;
            }
        }
    }

    private static string CleanType(string type) =>
        Regex.Replace(Regex.Replace(type, @"\s+", " ", Js), @"^(required|override|virtual|new|static)\s+", "", Js).Trim();

    private static List<TypeTemplate> ParseFile(string source)
    {
        var types = new List<TypeTemplate>();
        var matches = Declaration.Matches(source);
        for (var index = 0; index < matches.Count; index++)
        {
            var match = matches[index];
            var start = match.Index + match.Length;
            var end = index + 1 < matches.Count ? matches[index + 1].Index : source.Length;
            var body = source[start..end];
            var properties = new List<TemplateProperty>();
            var seen = new HashSet<string>();
            foreach (Match property in Property.Matches(body))
            {
                var name = property.Groups[2].Value;
                if (!seen.Add(name.ToLowerInvariant())) continue;
                properties.Add(new TemplateProperty { Name = name, Type = CleanType(property.Groups[1].Value) });
            }
            var positional = match.Groups[3].Success ? match.Groups[3].Value : "";
            if (positional.Length > 0 && properties.Count == 0)
            {
                foreach (var parameter in positional.Split(','))
                {
                    var parts = Regex.Split(parameter.Trim(), @"\s+", Js).Where(p => p.Length > 0).ToArray();
                    if (parts.Length < 2) continue;
                    var name = Regex.Replace(parts[^1], "[,=].*$", "", Js);
                    var type = CleanType(string.Join(' ', parts[..^1]));
                    if (name.Length == 0 || seen.Contains(name.ToLowerInvariant()) || name.StartsWith("this", StringComparison.Ordinal)) continue;
                    seen.Add(name.ToLowerInvariant());
                    properties.Add(new TemplateProperty { Name = name, Type = type });
                }
            }
            if (properties.Count > 0) types.Add(new TypeTemplate { Name = match.Groups[2].Value, Properties = properties });
        }
        return types;
    }

    private static List<TypeTemplate> Expand(Dictionary<string, List<TypeTemplate>> byName, IEnumerable<string> names, string? hint)
    {
        var selected = new List<TypeTemplate>();
        var seen = new HashSet<string>();
        var queue = new Queue<string>(names);
        while (queue.Count > 0)
        {
            var name = queue.Dequeue();
            if (!seen.Add(name)) continue;
            if (!byName.TryGetValue(name, out var candidates) || candidates.Count == 0) continue;
            var type = candidates.FirstOrDefault(c => hint is not null && c.Source!.Contains(hint)) ?? candidates[0];
            selected.Add(new TypeTemplate { Name = type.Name, Source = type.Source, Properties = type.Properties });
            foreach (var property in type.Properties)
            {
                foreach (Match nested in TypeName.Matches(property.Type))
                {
                    if (!Primitives.Contains(nested.Value) && byName.ContainsKey(nested.Value)) queue.Enqueue(nested.Value);
                }
            }
        }
        return selected;
    }

    private static JsonObject SampleObject(TypeTemplate template, Dictionary<string, TypeTemplate> templates, int depth)
    {
        var sample = new JsonObject();
        foreach (var property in template.Properties) sample[property.Name] = SemanticValue(property.Name, property.Type, templates, depth);
        return sample;
    }

    private static bool Is(string pattern, string value, RegexOptions options = Js) => Regex.IsMatch(value, pattern, options);

    private static JsonNode? SemanticValue(string name, string type, Dictionary<string, TypeTemplate> templates, int depth)
    {
        var lowerName = name.ToLowerInvariant();
        var clean = Regex.Replace(type, @"[?[\]]", "", Js);
        var collection = Regex.Match(clean, "(?:IEnumerable|IReadOnlyCollection|ICollection|List)<(.+)>", Js);
        if (collection.Success) return new JsonArray(SemanticValue(name, collection.Groups[1].Value, templates, depth + 1));
        if (depth < 3 && templates.TryGetValue(clean, out var nested)) return SampleObject(nested, templates, depth + 1);

        if (Is("firstname|^name$", lowerName)) return "Mohamad";
        if (Is("lastname|familyname", lowerName)) return "Ahmadi";
        if (Is("email", lowerName)) return "mohamad.ahmadi@example.com";
        if (Is("phone|mobile", lowerName)) return "+989121234567";
        if (Is("sourceiban", lowerName)) return "IR120170000000123456789001";
        if (Is("destinationiban|iban", lowerName)) return "IR820540102680020817909002";
        if (Is("maintrackerid", lowerName)) return "MAIN-20261020-0001";
        if (Is("trackerid", lowerName)) return "TRK-20261020-0001";
        if (Is("referenceid", lowerName)) return "REF-20261020-0001";
        if (Is("correlationid", lowerName)) return "CORR-20261020-0001";
        if (Is("paymentid", lowerName)) return "PAY-20261020-0001";
        if (Is("creatorid|updaterid|userid", lowerName)) return "user-1001";
        if (Is("description", lowerName)) return "Sample payment description";
        if (Is("message", lowerName)) return "Operation completed successfully";
        if (Is("resource", lowerName)) return "payment-order:1001";
        if (Is("lockid", lowerName)) return "lock-20261020-0001";
        if (Is("byte|short|int|long", clean)) return 1;
        if (Is("code", lowerName)) return "SAMPLE_CODE";
        if (Is("status|state", lowerName)) return "Created";
        if (Is("scope", lowerName)) return "payment-api";
        if (Is("url", lowerName)) return "https://service.example.test/api";

        if (Is("DateTime|DateOnly", clean)) return "2026-10-20T12:00:00+03:30";
        if (Is("Guid", clean)) return "11111111-2222-3333-4444-555555555555";
        if (Is("bool", clean, Js | RegexOptions.IgnoreCase)) return true;
        if (Is("decimal|double|float", clean) || Is("amount", lowerName)) return 1250000;
        if (Is("count|number|total|current|^id$", lowerName)) return 1;
        if (Is("TimeSpan", clean)) return "00:05:00";
        if (Is("string|char", clean)) return $"{HumanLabel(name)} sample";
        return $"{(clean.Length > 0 ? clean : "value")} sample";
    }

    private static string HumanLabel(string value) => Regex.Replace(value, "([a-z0-9])([A-Z])", "$1 $2", Js).ToLowerInvariant();
}
