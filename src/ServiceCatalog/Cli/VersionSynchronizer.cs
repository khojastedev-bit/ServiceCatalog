using System.Diagnostics;
using System.Net;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ServiceCatalog.Catalog;

namespace ServiceCatalog.Cli;

/// <summary>
/// Rewrites appspec.versions.json from each ServiceHost repository's VersionHelper.GetVersion. Repositories are listed
/// from the Azure DevOps project in appspec.sources.json (Windows credentials) and cloned into the workspace when missing.
/// </summary>
public static class VersionSynchronizer
{
    private static readonly HashSet<string> IgnoredDirectories = [".git", "bin", "obj", "node_modules", "dist", "desktop-app", "desktop-app-documented"];
    private static readonly char Sep = Path.DirectorySeparatorChar;

    public static int Run(string configDir)
    {
        var sources = ConfigFiles.ReadOptional<SourcesDocument>(configDir, ConfigFiles.Sources);
        var projectUrl = sources.AzureDevOpsProject?.TrimEnd('/')
            ?? throw new InvalidOperationException($"Set azureDevOpsProject in {ConfigFiles.Sources} to synchronize versions.");
        var versionsPath = Path.Combine(configDir, ConfigFiles.Versions);
        var servicesRoot = ConfigLocator.WorkspaceRoot(configDir, sources);
        var knowledgeBase = Path.GetFileName(Directory.GetParent(configDir)!.FullName);
        var current = File.Exists(versionsPath) ? CatalogJson.Read<VersionsDocument>(versionsPath).ServiceHostVersions : [];
        var versions = new Dictionary<string, string>();
        var removed = new List<string>();

        foreach (var repositoryName in ListRemoteRepositories(projectUrl))
        {
            if (repositoryName == knowledgeBase || sources.ExcludeRepositories.Contains(repositoryName)) continue;
            var id = CatalogId(repositoryName, sources);
            var repositoryPath = EnsureRepository(projectUrl, servicesRoot, repositoryName);
            if (repositoryPath is null)
            {
                if (current.ContainsKey(id)) removed.Add($"{id} ({repositoryName})");
                continue;
            }
            var version = ReadServiceHostVersion(repositoryPath, repositoryName);
            if (version is not null) versions[id] = version;
            else if (current.TryGetValue(id, out var existing)) versions[id] = existing;
        }
        removed.AddRange(current.Keys.Where(id => !versions.ContainsKey(id)));

        if (versions.Count == 0) throw new InvalidOperationException("No existing ServiceHost repositories were found.");
        var releaseLines = versions.Values.Select(v => string.Join('.', v.Split('.').Take(2))).Distinct().ToList();
        if (releaseLines.Count != 1) throw new InvalidOperationException($"ServiceHost versions do not share one major/minor line: {string.Join(", ", releaseLines)}");

        var maxPatch = versions.Values.Max(v => int.Parse(v.Split('.')[2]));
        var catalogVersion = $"{releaseLines[0]}.{maxPatch}";
        var orderedIds = current.Keys.Where(versions.ContainsKey)
            .Concat(versions.Keys.Where(id => !current.ContainsKey(id)).Order(StringComparer.Ordinal))
            .ToList();

        var hostVersions = new JsonObject();
        foreach (var id in orderedIds) hostVersions[id] = versions[id];
        File.WriteAllText(versionsPath, CatalogJson.Format(new JsonObject
        {
            ["version"] = catalogVersion,
            ["serviceHostVersions"] = hostVersions,
        }));

        Console.WriteLine($"synced {orderedIds.Count} existing ServiceHost versions; catalog version {catalogVersion}");
        if (removed.Count > 0) Console.WriteLine($"removed missing repositories: {string.Join(", ", removed.Distinct())}");
        return 0;
    }

    private static List<string> ListRemoteRepositories(string projectUrl)
    {
        using var handler = new HttpClientHandler { UseDefaultCredentials = true, Credentials = CredentialCache.DefaultCredentials };
        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(60) };
        var response = client.GetStringAsync($"{projectUrl}/_apis/git/repositories?api-version=7.0").GetAwaiter().GetResult();
        var names = (JsonNode.Parse(response)?["value"]?.AsArray() ?? [])
            .Select(r => r?["name"]?.ToString()?.Trim())
            .Where(n => !string.IsNullOrEmpty(n))
            .Select(n => n!)
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToList();
        if (names.Count == 0) throw new InvalidOperationException("The Azure DevOps project did not return any repositories.");
        return names;
    }

    /// <summary>Exact mapping from appspec.sources.json, else prefix replacement and kebab case: Providers.Mellat → provider-mellat.</summary>
    public static string CatalogId(string repositoryName, SourcesDocument sources)
    {
        if (sources.RepositoryIds.TryGetValue(repositoryName, out var mapped)) return mapped;
        var name = repositoryName;
        foreach (var (prefix, replacement) in sources.RepositoryPrefixes)
        {
            if (name.StartsWith(prefix, StringComparison.Ordinal))
            {
                name = replacement + name[prefix.Length..];
                break;
            }
        }
        return Regex.Replace(Regex.Replace(name, "([a-z0-9])([A-Z])", "$1-$2"), "[._]+", "-").ToLowerInvariant();
    }

    private static string? EnsureRepository(string projectUrl, string servicesRoot, string name)
    {
        var path = Path.Combine(servicesRoot, name);
        if (Directory.Exists(path)) return path;
        try
        {
            using var git = Process.Start(new ProcessStartInfo("git") { ArgumentList = { "clone", $"{projectUrl}/_git/{name}", path } })!;
            git.WaitForExit();
        }
        catch (Exception)
        {
            return null;
        }
        return Directory.Exists(path) ? path : null;
    }

    private static IEnumerable<string> VersionHelperFiles(string directory)
    {
        foreach (var entry in new DirectoryInfo(directory).EnumerateFileSystemInfos())
        {
            if (IgnoredDirectories.Contains(entry.Name)) continue;
            if (entry is DirectoryInfo sub) foreach (var file in VersionHelperFiles(sub.FullName)) yield return file;
            else if (entry.Name == "VersionHelper.cs") yield return entry.FullName;
        }
    }

    private static string? ReadServiceHostVersion(string repositoryPath, string repositoryName)
    {
        var marker = $"{Sep}src{Sep}code{Sep}";
        var files = VersionHelperFiles(repositoryPath).Where(p => p.Contains(marker)).ToList();
        var domainFiles = files.Where(p => p.Contains($"Domain.Contracts{Sep}")).ToList();
        var candidates = domainFiles.Count > 0 ? domainFiles : files;
        var selected = candidates.FirstOrDefault(p =>
        {
            var projectName = p[(p.IndexOf(marker, StringComparison.Ordinal) + marker.Length)..].Split(Sep)[0];
            return projectName.Contains(repositoryName, StringComparison.OrdinalIgnoreCase);
        }) ?? candidates.FirstOrDefault();
        if (selected is null) return null;

        var source = string.Join('\n', File.ReadAllLines(selected).Where(l => !l.Trim().StartsWith("//", StringComparison.Ordinal)));
        var match = Regex.Match(source, @"GetVersion\s*=>\s*""(\d+\.\d+\.\d+)""");
        if (!match.Success) throw new InvalidOperationException($"{selected} does not contain an active semantic GetVersion value.");
        return match.Groups[1].Value;
    }
}
