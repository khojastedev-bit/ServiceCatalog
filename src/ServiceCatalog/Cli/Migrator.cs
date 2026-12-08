using System.Text.Json.Nodes;
using ServiceCatalog.Catalog;

namespace ServiceCatalog.Cli;

/// <summary>
/// `service-catalog migrate`: converts configs written in the previous format (layers/relationships, nested
/// components, code "sides", context displayNames) into the readable format: view files with nodes and edges,
/// plus appspec.node-details.json, appspec.edge-details.json, and appspec.styles.json. Nothing shown is lost:
/// a value that cannot move to a shared file stays inline on its node or edge.
/// </summary>
public static class Migrator
{
    public static int Run(string configDir, bool backup)
    {
        var legacy = ViewDiscovery.FacetFiles(configDir)
            .Where(f => SpecFormat.LegacyReason(f, CatalogJson.ReadNode(Path.Combine(configDir, f))) is not null)
            .ToList();
        if (legacy.Count == 0)
        {
            Console.WriteLine("Nothing to migrate: the files already use the current format.");
            return 0;
        }
        foreach (var file in new[] { ConfigFiles.NodeDetails, ConfigFiles.EdgeDetails, ConfigFiles.Styles })
        {
            if (File.Exists(Path.Combine(configDir, file)))
            {
                Console.Error.WriteLine($"{file} already exists, so the folder is partly migrated. Restore the previous files or move {file} away, then run migrate again.");
                return 1;
            }
        }

        T? Legacy<T>(string file) where T : class, new() =>
            legacy.Contains(file) ? CatalogJson.Read<T>(Path.Combine(configDir, file)) : null;

        var model = new SpecFormat.Model
        {
            Context = Legacy<AppContextDocument>(ConfigFiles.Context),
            Catalog = Legacy<CatalogDocument>(ConfigFiles.Catalog),
            Architecture = Legacy<ArchitectureDocument>(ConfigFiles.Architecture),
            Flows = Legacy<CodeFlowsDocument>(ConfigFiles.CodeFlows),
            Diagrams = legacy.Where(f => ViewDiscovery.DiagramFiles(configDir).Contains(f))
                .Select(f => (ViewDiscovery.DiagramId(f), CatalogJson.Read<DiagramDocument>(Path.Combine(configDir, f))))
                .ToList(),
        };
        var files = SpecFormat.Write(model);

        // Field names in the rules follow the new edge fields.
        var rulesPath = Path.Combine(configDir, ConfigFiles.Rules);
        if (File.Exists(rulesPath) && CatalogJson.ReadNode(rulesPath) is JsonObject rules && rules["requiredRelationshipFields"] is JsonArray fields)
        {
            rules["requiredRelationshipFields"] = new JsonArray(fields
                .Select(f => f?.ToString() ?? "")
                .Select(f => (JsonNode?)JsonValue.Create(SpecFormat.RenamedEdgeFields.GetValueOrDefault(f, f)))
                .ToArray());
            files[ConfigFiles.Rules] = rules;
        }

        if (backup)
        {
            var backupDir = Path.Combine(configDir, ".backup", DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(backupDir);
            foreach (var file in files.Keys.Where(f => File.Exists(Path.Combine(configDir, f))))
            {
                File.Copy(Path.Combine(configDir, file), Path.Combine(backupDir, file));
            }
            Console.WriteLine($"backup   {Path.GetRelativePath(configDir, backupDir)}");
        }

        foreach (var (file, document) in files)
        {
            var existed = File.Exists(Path.Combine(configDir, file));
            CatalogJson.Write(Path.Combine(configDir, file), document);
            Console.WriteLine($"{(existed ? "rewrote " : "created ")} {file}");
        }
        Console.WriteLine("Done. Run `service-catalog check` and review the changes.");
        return 0;
    }
}
