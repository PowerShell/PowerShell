// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Text.Json;
using DotShell.Nix.Packaging;
using DotShell.Nix.Runtime;
using DotShell.Nix.Models;

namespace DotShell.Nix.Services;

public sealed class DotPackageDiscoveryService
{
    public IReadOnlyList<DotPackageInfo> List(IEnumerable<string>? roots = null)
    {
        var packages = new List<DotPackageInfo>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (string root in roots ?? DotPackageSearchPaths.GetDiscoveryRoots())
        {
            if (!Directory.Exists(root))
            {
                continue;
            }

            foreach (string moduleDirectory in EnumerateModuleDirectories(root))
            {
                DotPackageInfo? info = ReadPackage(root, moduleDirectory);
                if (info is null)
                {
                    continue;
                }

                string key = $"{info.Name}|{info.Source}";
                if (seen.Add(key))
                {
                    packages.Add(info);
                }
            }
        }

        return packages;
    }

    private static IEnumerable<string> EnumerateModuleDirectories(string root)
    {
        foreach (string directory in Directory.GetDirectories(root))
        {
            string name = Path.GetFileName(directory);
            if (DotPackageManifestReader.FindManifestPath(directory, name) is not null)
            {
                yield return directory;
                continue;
            }

            foreach (string versionDirectory in Directory.GetDirectories(directory))
            {
                if (DotPackageManifestReader.FindManifestPath(versionDirectory, name) is not null)
                {
                    yield return versionDirectory;
                }
            }
        }
    }

    private static DotPackageInfo? ReadPackage(string modulesRoot, string moduleDirectory)
    {
        string folderName = new DirectoryInfo(
            Version.TryParse(Path.GetFileName(moduleDirectory), out _)
                ? Directory.GetParent(moduleDirectory)!.FullName
                : moduleDirectory).Name;

        string? manifestPath = DotPackageManifestReader.FindManifestPath(moduleDirectory, folderName);
        if (manifestPath is null)
        {
            return null;
        }

        DotPackageManifest manifest = DotPackageManifestReader.Read(File.ReadAllText(manifestPath));
        JsonElement? packageJson = TryReadPackageJson(modulesRoot, moduleDirectory);

        string name = TryJsonString(packageJson, "moduleName") ?? folderName;
        string? version = TryJsonString(packageJson, "version") ?? manifest["ModuleVersion"];
        string? kind = TryJsonString(packageJson, "kind") ?? InferKind(moduleDirectory, folderName, manifest["RootModule"]);
        string source = moduleDirectory;
        string? storePath = TryGetStorePath(moduleDirectory);

        return new DotPackageInfo
        {
            Name = name,
            Version = version,
            Kind = kind,
            Source = source,
            NixStorePath = storePath,
            RuntimeDeps = TryJsonStringArray(packageJson, "runtimeDeps"),
            RequiredModules = TryJsonStringArray(packageJson, "requiredModules"),
            Description = TryJsonString(packageJson, "description") ?? manifest["Description"],
        };
    }

    private static JsonElement? TryReadPackageJson(string modulesRoot, string moduleDirectory)
    {
        string[] candidates =
        {
            Path.Combine(moduleDirectory, "dotpackage.json"),
            Path.Combine(moduleDirectory, "package.json"),
            Path.Combine(Directory.GetParent(modulesRoot)?.FullName ?? modulesRoot, "package.json"),
            Path.Combine(modulesRoot, "..", "package.json"),
        };

        foreach (string candidate in candidates)
        {
            string full = Path.GetFullPath(candidate);
            if (!File.Exists(full))
            {
                continue;
            }

            try
            {
                using JsonDocument document = JsonDocument.Parse(File.ReadAllText(full));
                return document.RootElement.Clone();
            }
            catch (JsonException)
            {
                return null;
            }
        }

        return null;
    }

    private static string InferKind(string moduleDirectory, string moduleName, string? rootModule)
    {
        bool hasDll = File.Exists(Path.Combine(moduleDirectory, moduleName + ".dll"))
            || (rootModule?.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ?? false);
        bool hasScript = File.Exists(Path.Combine(moduleDirectory, moduleName + ".dsm"))
            || File.Exists(Path.Combine(moduleDirectory, moduleName + ".psm1"));
        return (hasDll, hasScript) switch
        {
            (true, true) => "hybrid",
            (true, false) => "binary",
            _ => "script",
        };
    }

    private static string? TryGetStorePath(string path)
    {
        const string prefix = "/nix/store/";
        int index = path.IndexOf(prefix, StringComparison.Ordinal);
        if (index < 0)
        {
            return path.Contains("/nix/store/", StringComparison.Ordinal) ? path : null;
        }

        string rest = path[index..];
        string[] parts = rest.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2 ? "/" + parts[0] + "/" + parts[1] : rest;
    }

    private static string? TryJsonString(JsonElement? element, string name)
    {
        if (element is JsonElement json && json.ValueKind == JsonValueKind.Object && json.TryGetProperty(name, out JsonElement value))
        {
            return value.ValueKind == JsonValueKind.String ? value.GetString() : value.ToString();
        }

        return null;
    }

    private static IReadOnlyList<string> TryJsonStringArray(JsonElement? element, string name)
    {
        if (element is not JsonElement json || json.ValueKind != JsonValueKind.Object || !json.TryGetProperty(name, out JsonElement value) || value.ValueKind != JsonValueKind.Array)
        {
            return Array.Empty<string>();
        }

        return value.EnumerateArray()
            .Select(item => item.ValueKind == JsonValueKind.String ? item.GetString() ?? string.Empty : item.ToString())
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .ToArray();
    }
}
