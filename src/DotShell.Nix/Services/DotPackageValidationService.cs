// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Text.Json;
using DotShell.Nix.Models;
using DotShell.Nix.Packaging;

namespace DotShell.Nix.Services;

public sealed class DotPackageValidationService
{
    public DotPackageValidationResult Validate(string path)
    {
        string fullPath = Path.GetFullPath(path);
        var result = new DotPackageValidationResult { Path = fullPath };

        if (!Directory.Exists(fullPath) && !File.Exists(fullPath))
        {
            result.Errors.Add($"Path '{fullPath}' does not exist.");
            return result;
        }

        string moduleDirectory = ResolveModuleDirectory(fullPath);
        string folderName = new DirectoryInfo(moduleDirectory).Name;
        if (Version.TryParse(folderName, out _) && Directory.GetParent(moduleDirectory) is DirectoryInfo parent)
        {
            folderName = parent.Name;
        }

        string? manifestPath = DotPackageManifestReader.FindManifestPath(moduleDirectory, folderName);
        if (manifestPath is null)
        {
            result.Errors.Add($"Missing module manifest (.dsd or .psd1) in '{moduleDirectory}'.");
            ScanForbidden(fullPath, result);
            return Finish(result, folderName, null, null);
        }

        string manifestText = File.ReadAllText(manifestPath);
        DotPackageManifest manifest = DotPackageManifestReader.Read(manifestText);
        if (!manifest.HasHashtableSyntax)
        {
            result.Errors.Add($"Manifest '{manifestPath}' is not a PowerShell data hashtable.");
        }

        Require(manifest, "ModuleVersion", result);
        Require(manifest, "RootModule", result);

        if (manifest["CompatibleDotShellVersion"] is null && manifest["PowerShellVersion"] is null)
        {
            result.Warnings.Add("Manifest is missing CompatibleDotShellVersion.");
        }

        if (!manifest.RawText.Contains("FunctionsToExport", StringComparison.OrdinalIgnoreCase)
            && !manifest.RawText.Contains("CmdletsToExport", StringComparison.OrdinalIgnoreCase))
        {
            result.Warnings.Add("Manifest should declare FunctionsToExport or CmdletsToExport.");
        }

        string moduleName = Path.GetFileNameWithoutExtension(manifestPath);
        if (!string.Equals(moduleName, folderName, StringComparison.OrdinalIgnoreCase)
            && !Version.TryParse(new DirectoryInfo(moduleDirectory).Name, out _))
        {
            result.Errors.Add($"Module name '{moduleName}' does not match folder '{folderName}'.");
        }

        string? rootModule = manifest["RootModule"];
        DotPackageKind? kind = null;
        if (!string.IsNullOrWhiteSpace(rootModule))
        {
            string rootPath = Path.Combine(moduleDirectory, rootModule);
            if (!File.Exists(rootPath))
            {
                result.Errors.Add($"RootModule '{rootModule}' was not found in '{moduleDirectory}'.");
            }

            bool hasDll = File.Exists(Path.Combine(moduleDirectory, moduleName + ".dll"))
                || rootModule.EndsWith(".dll", StringComparison.OrdinalIgnoreCase);
            bool hasScript = File.Exists(Path.Combine(moduleDirectory, moduleName + ".dsm"))
                || File.Exists(Path.Combine(moduleDirectory, moduleName + ".psm1"))
                || rootModule.EndsWith(".dsm", StringComparison.OrdinalIgnoreCase)
                || rootModule.EndsWith(".psm1", StringComparison.OrdinalIgnoreCase);

            kind = (hasDll, hasScript) switch
            {
                (true, true) => DotPackageKind.Hybrid,
                (true, false) => DotPackageKind.Binary,
                _ => DotPackageKind.Script,
            };
        }

        ValidatePackageNix(fullPath, moduleDirectory, result);
        ValidatePackageJson(fullPath, moduleDirectory, result);
        ScanForbidden(fullPath, result);

        return Finish(result, moduleName, manifest["ModuleVersion"], kind);
    }

    private static string ResolveModuleDirectory(string path)
    {
        if (File.Exists(path))
        {
            return Path.GetDirectoryName(path)!;
        }

        string storeModules = Path.Combine(path, "share", "dotshell", "Modules");
        if (Directory.Exists(storeModules))
        {
            string[] modules = Directory.GetDirectories(storeModules);
            if (modules.Length == 1)
            {
                return ResolveVersioned(modules[0]);
            }
        }

        return ResolveVersioned(path);
    }

    private static string ResolveVersioned(string directory)
    {
        string name = new DirectoryInfo(directory).Name;
        if (DotPackageManifestReader.FindManifestPath(directory, name) is not null)
        {
            return directory;
        }

        foreach (string child in Directory.GetDirectories(directory))
        {
            if (Version.TryParse(Path.GetFileName(child), out _)
                && DotPackageManifestReader.FindManifestPath(child, name) is not null)
            {
                return child;
            }
        }

        return directory;
    }

    private static void Require(DotPackageManifest manifest, string key, DotPackageValidationResult result)
    {
        if (string.IsNullOrWhiteSpace(manifest[key]))
        {
            result.Errors.Add($"Manifest is missing required field {key}.");
        }
    }

    private static void ValidatePackageNix(string root, string moduleDirectory, DotPackageValidationResult result)
    {
        string? packageNix = FirstExisting(
            Path.Combine(root, "package.nix"),
            Path.Combine(moduleDirectory, "package.nix"),
            Path.Combine(Directory.GetParent(moduleDirectory)?.FullName ?? root, "package.nix"));

        if (packageNix is null)
        {
            result.Warnings.Add("package.nix was not found; nixpkgs callPackage builds expect this file.");
            return;
        }

        string text = File.ReadAllText(packageNix);
        if (!text.Contains("buildDotShellPackage", StringComparison.Ordinal))
        {
            result.Errors.Add("package.nix must call buildDotShellPackage.");
        }
    }

    private static void ValidatePackageJson(string root, string moduleDirectory, DotPackageValidationResult result)
    {
        string? jsonPath = FirstExisting(
            Path.Combine(root, "share", "dotshell", "package.json"),
            Path.Combine(root, "package.json"),
            Path.Combine(root, "dotpackage.json"),
            Path.Combine(moduleDirectory, "dotpackage.json"),
            Path.Combine(moduleDirectory, "package.json"),
            Path.Combine(Directory.GetParent(moduleDirectory)?.Parent?.Parent?.FullName ?? root, "package.json"));

        if (jsonPath is null)
        {
            return;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(jsonPath));
            JsonElement rootElement = document.RootElement;
            foreach (string required in new[] { "schemaVersion", "pname", "moduleName", "kind" })
            {
                if (!rootElement.TryGetProperty(required, out _))
                {
                    result.Errors.Add($"package.json is missing '{required}'.");
                }
            }
        }
        catch (JsonException ex)
        {
            result.Errors.Add($"package.json is invalid JSON: {ex.Message}");
        }
    }

    private static void ScanForbidden(string root, DotPackageValidationResult result)
    {
        foreach (string hit in ForbiddenPackageReferenceScanner.Scan(Directory.Exists(root) ? root : Path.GetDirectoryName(root)!))
        {
            result.Warnings.Add(hit);
        }
    }

    private static string? FirstExisting(params string[] paths)
    {
        foreach (string path in paths)
        {
            if (File.Exists(path))
            {
                return path;
            }
        }

        return null;
    }

    private static DotPackageValidationResult Finish(
        DotPackageValidationResult result,
        string? moduleName,
        string? version,
        DotPackageKind? kind)
    {
        return new DotPackageValidationResult
        {
            Path = result.Path,
            ModuleName = moduleName,
            Version = version,
            Kind = kind,
            Errors = result.Errors,
            Warnings = result.Warnings,
        };
    }
}
