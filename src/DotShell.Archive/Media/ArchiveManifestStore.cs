// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Text.Json;
using DotShell.Archive.Models;
using DotShell.Archive.Runtime;

namespace DotShell.Archive.Media;

public static class ArchiveManifestStore
{
    public const string FileName = "archive-manifest.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static string Write(string directory, ArchiveManifest manifest)
    {
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, FileName);
        File.WriteAllText(path, JsonSerializer.Serialize(manifest, JsonOptions));
        return path;
    }

    public static ArchiveManifest Read(string path)
    {
        string manifestPath = Directory.Exists(path) ? Path.Combine(path, FileName) : path;
        string json = File.ReadAllText(manifestPath);
        return JsonSerializer.Deserialize<ArchiveManifest>(json, JsonOptions)
            ?? throw new InvalidDataException($"Unable to parse {manifestPath}.");
    }

    public static ArchiveManifest FromDirectory(string directory, string sourceUrl, string tool, string kind)
    {
        var manifest = new ArchiveManifest
        {
            SourceUrl = sourceUrl,
            Timestamp = DateTimeOffset.UtcNow,
            Tool = tool,
            Kind = kind,
        };

        if (!Directory.Exists(directory))
        {
            return manifest;
        }

        foreach (string file in Directory.GetFiles(directory, "*", SearchOption.AllDirectories))
        {
            if (string.Equals(Path.GetFileName(file), FileName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var info = new FileInfo(file);
            manifest.Files.Add(new ArchiveManifestFile
            {
                Path = Path.GetRelativePath(directory, file),
                Sha256 = Sha256Digest.HexFile(file),
                Bytes = info.Length,
            });
        }

        return manifest;
    }

    public static MediaArchiveVerifyResult Verify(string path)
    {
        string manifestPath = Directory.Exists(path) ? Path.Combine(path, FileName) : path;
        string directory = Path.GetDirectoryName(manifestPath) ?? ".";
        var errors = new List<string>();
        ArchiveManifest manifest = Read(manifestPath);
        foreach (ArchiveManifestFile file in manifest.Files)
        {
            string full = Path.IsPathRooted(file.Path) ? file.Path : Path.Combine(directory, file.Path);
            if (!File.Exists(full))
            {
                errors.Add($"Missing file: {file.Path}");
                continue;
            }

            string actual = Sha256Digest.HexFile(full);
            if (!Sha256Digest.EqualsDigest(file.Sha256, actual))
            {
                errors.Add($"SHA-256 mismatch for {file.Path}: expected {file.Sha256}, actual {actual}.");
            }
        }

        return new MediaArchiveVerifyResult
        {
            ManifestPath = manifestPath,
            Passed = errors.Count == 0,
            FilesChecked = manifest.Files.Count,
            Errors = errors,
        };
    }

    public static IReadOnlyList<ArchiveManifest> List(string directory)
    {
        if (!Directory.Exists(directory))
        {
            return Array.Empty<ArchiveManifest>();
        }

        var manifests = new List<ArchiveManifest>();
        foreach (string file in Directory.GetFiles(directory, FileName, SearchOption.AllDirectories))
        {
            manifests.Add(Read(file));
        }

        return manifests;
    }
}
