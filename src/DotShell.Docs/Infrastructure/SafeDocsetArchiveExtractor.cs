// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Formats.Tar;
using System.IO.Compression;
using DotShell.Docs.Abstractions;
using DotShell.Docs.Parsing;

namespace DotShell.Docs.Infrastructure;

public sealed class SafeDocsetArchiveExtractor : IDocsetArchiveExtractor
{
    public string Extract(string archivePath, string destinationDirectory)
    {
        if (!File.Exists(archivePath))
        {
            throw new FileNotFoundException("Docset archive was not found.", archivePath);
        }

        Directory.CreateDirectory(destinationDirectory);
        string extractRoot = Path.Combine(destinationDirectory, ".extract-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(extractRoot);

        try
        {
            if (IsZip(archivePath))
            {
                ExtractZip(archivePath, extractRoot);
            }
            else if (IsTarGz(archivePath))
            {
                ExtractTarGz(archivePath, extractRoot);
            }
            else
            {
                throw new InvalidDataException($"Unsupported docset archive '{archivePath}'. Use .tgz, .tar.gz, or .zip.");
            }

            string bundle = FindDocsetBundle(extractRoot)
                ?? throw new InvalidDataException($"Archive '{archivePath}' does not contain a .docset bundle.");

            string bundleName = Path.GetFileName(bundle.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (string.Equals(Path.GetFullPath(bundle), Path.GetFullPath(extractRoot), StringComparison.Ordinal)
                || !bundleName.EndsWith(".docset", StringComparison.OrdinalIgnoreCase))
            {
                bundleName = GuessBundleName(archivePath);
            }

            if (!bundleName.EndsWith(".docset", StringComparison.OrdinalIgnoreCase))
            {
                bundleName += ".docset";
            }

            string finalPath = Path.Combine(destinationDirectory, bundleName);
            if (Directory.Exists(finalPath))
            {
                Directory.Delete(finalPath, recursive: true);
            }

            Directory.Move(bundle, finalPath);
            return finalPath;
        }
        finally
        {
            if (Directory.Exists(extractRoot))
            {
                Directory.Delete(extractRoot, recursive: true);
            }
        }
    }

    public static void CopyDocsetDirectory(string sourceDocset, string destinationDirectory)
    {
        string name = Path.GetFileName(sourceDocset.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (!name.EndsWith(".docset", StringComparison.OrdinalIgnoreCase))
        {
            name += ".docset";
        }

        string dest = Path.Combine(destinationDirectory, name);
        if (Directory.Exists(dest))
        {
            Directory.Delete(dest, recursive: true);
        }

        CopyDirectory(sourceDocset, dest);
    }

    internal static string ResolveSafePath(string root, string entryName)
    {
        if (string.IsNullOrWhiteSpace(entryName))
        {
            throw new InvalidDataException("Archive entry has an empty name.");
        }

        string normalized = entryName.Replace('\\', '/');
        if (normalized.StartsWith('/') || Path.IsPathRooted(entryName) || normalized.Contains("://", StringComparison.Ordinal))
        {
            throw new InvalidDataException($"Archive entry '{entryName}' uses an absolute path.");
        }

        string[] parts = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Any(part => part == ".."))
        {
            throw new InvalidDataException($"Archive entry '{entryName}' contains a path traversal segment.");
        }

        string combined = Path.GetFullPath(Path.Combine(root, Path.Combine(parts)));
        if (!DocPathResolver.IsWithinRoot(root, combined) &&
            !string.Equals(Path.GetFullPath(combined), Path.GetFullPath(root), StringComparison.Ordinal))
        {
            throw new InvalidDataException($"Archive entry '{entryName}' escapes the extraction directory.");
        }

        return combined;
    }

    private static void ExtractZip(string archivePath, string extractRoot)
    {
        using ZipArchive archive = ZipFile.OpenRead(archivePath);
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            string target = ResolveSafePath(extractRoot, entry.FullName);
            if (string.IsNullOrEmpty(entry.Name) || entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\'))
            {
                Directory.CreateDirectory(target);
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target, overwrite: true);
        }
    }

    private static void ExtractTarGz(string archivePath, string extractRoot)
    {
        using FileStream file = File.OpenRead(archivePath);
        using var gzip = new GZipStream(file, CompressionMode.Decompress);
        using var reader = new TarReader(gzip);
        while (reader.GetNextEntry() is TarEntry entry)
        {
            if (entry.EntryType is TarEntryType.Directory)
            {
                Directory.CreateDirectory(ResolveSafePath(extractRoot, entry.Name));
                continue;
            }

            if (entry.EntryType is TarEntryType.SymbolicLink or TarEntryType.HardLink)
            {
                throw new InvalidDataException($"Archive link entry '{entry.Name}' is not allowed.");
            }

            if (entry.DataStream is null)
            {
                continue;
            }

            string target = ResolveSafePath(extractRoot, entry.Name);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using FileStream output = File.Create(target);
            entry.DataStream.CopyTo(output);
        }
    }

    private static string? FindDocsetBundle(string extractRoot)
    {
        if (File.Exists(Path.Combine(extractRoot, "Contents", "Info.plist")))
        {
            return extractRoot;
        }

        foreach (string directory in Directory.EnumerateDirectories(extractRoot, "*", SearchOption.AllDirectories))
        {
            if (directory.EndsWith(".docset", StringComparison.OrdinalIgnoreCase)
                && File.Exists(Path.Combine(directory, "Contents", "Info.plist")))
            {
                return directory;
            }
        }

        return Directory.EnumerateDirectories(extractRoot)
            .FirstOrDefault(directory => File.Exists(Path.Combine(directory, "Contents", "Info.plist")));
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (string directory in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(source, directory);
            Directory.CreateDirectory(ResolveSafePath(destination, relative.Replace('\\', '/')));
        }

        foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(source, file);
            string target = ResolveSafePath(destination, relative.Replace('\\', '/'));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
    }

    private static string GuessBundleName(string archivePath)
    {
        string file = Path.GetFileName(archivePath);
        file = file.Replace(".tar.gz", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace(".tgz", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace(".zip", string.Empty, StringComparison.OrdinalIgnoreCase);
        if (file.EndsWith(".docset", StringComparison.OrdinalIgnoreCase))
        {
            return file;
        }

        return string.IsNullOrWhiteSpace(file) ? "docset.docset" : file + ".docset";
    }

    private static bool IsZip(string path)
    {
        return path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsTarGz(string path)
    {
        return path.EndsWith(".tgz", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase);
    }
}
