// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Text.RegularExpressions;
using DotShell.Docs.Models;

namespace DotShell.Docs.Parsing;

public static class DocPathResolver
{
    private static readonly Regex DashEntryPrefix = new(
        @"^<dash_entry_[^>]*>/?",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static string GetDocumentsDirectory(string docsetPath)
    {
        return Path.Combine(docsetPath, "Contents", "Resources", "Documents");
    }

    public static string GetIndexPath(string docsetPath)
    {
        return Path.Combine(docsetPath, "Contents", "Resources", "docSet.dsidx");
    }

    public static string GetInfoPlistPath(string docsetPath)
    {
        return Path.Combine(docsetPath, "Contents", "Info.plist");
    }

    public static (string RelativePath, string? Anchor) SplitPathAndAnchor(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return (string.Empty, null);
        }

        string cleaned = DashEntryPrefix.Replace(path.Trim(), string.Empty);
        cleaned = cleaned.Replace('\\', '/');

        int hash = cleaned.IndexOf('#');
        if (hash < 0)
        {
            return (cleaned, null);
        }

        string relative = cleaned[..hash];
        string anchor = cleaned[(hash + 1)..];
        return (relative, string.IsNullOrEmpty(anchor) ? null : Uri.UnescapeDataString(anchor));
    }

    public static string ResolveFullPath(string docsetPath, DocsetInfo info, string entryPath)
    {
        (string relative, _) = SplitPathAndAnchor(entryPath);
        string documents = GetDocumentsDirectory(docsetPath);

        if (string.IsNullOrEmpty(relative) && !string.IsNullOrEmpty(info.DashIndexFilePath))
        {
            relative = info.DashIndexFilePath;
        }

        string combined = Path.GetFullPath(Path.Combine(documents, relative.Replace('/', Path.DirectorySeparatorChar)));
        string root = Path.GetFullPath(documents);
        if (!IsWithinRoot(root, combined))
        {
            throw new InvalidOperationException($"Docset path '{entryPath}' escapes the Documents directory.");
        }

        if (!File.Exists(combined) && !string.IsNullOrEmpty(info.DashIndexFilePath))
        {
            string fallback = Path.GetFullPath(Path.Combine(documents, info.DashIndexFilePath.Replace('/', Path.DirectorySeparatorChar)));
            if (File.Exists(fallback) && IsWithinRoot(root, fallback))
            {
                return fallback;
            }
        }

        return combined;
    }

    public static string ToFileUri(string fullPath, string? anchor)
    {
        string uri = new Uri(Path.GetFullPath(fullPath)).AbsoluteUri;
        return string.IsNullOrEmpty(anchor) ? uri : uri + "#" + Uri.EscapeDataString(anchor);
    }

    public static bool IsWithinRoot(string root, string candidate)
    {
        string normalizedRoot = Path.GetFullPath(root)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        string normalizedCandidate = Path.GetFullPath(candidate);
        return normalizedCandidate.StartsWith(normalizedRoot, StringComparison.Ordinal)
            || string.Equals(
                normalizedCandidate.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                normalizedRoot.TrimEnd(Path.DirectorySeparatorChar),
                StringComparison.Ordinal);
    }
}
