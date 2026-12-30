// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Docs.Abstractions;
using DotShell.Docs.Models;
using DotShell.Docs.Parsing;
using DotShell.Docs.Runtime;

namespace DotShell.Docs.Services;

public sealed class DocsetDiscoveryService
{
    private readonly IDocsetIndexReader _indexReader;

    public DocsetDiscoveryService(IDocsetIndexReader indexReader)
    {
        _indexReader = indexReader;
    }

    public IReadOnlyList<DotDocset> List(IReadOnlyList<string>? names = null)
    {
        var results = new List<DotDocset>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (DocsetSearchRoot root in DocsetSearchPaths.GetExistingRoots())
        {
            foreach (string bundle in EnumerateDocsets(root.Path))
            {
                DotDocset? docset = TryRead(bundle, root.Source);
                if (docset is null)
                {
                    continue;
                }

                if (!seen.Add(docset.Identifier))
                {
                    continue;
                }
                if (names is { Count: > 0 } && !names.Any(name => Matches(docset, name)))
                {
                    continue;
                }

                results.Add(docset);
            }
        }

        return results;
    }

    public DotDocset GetRequired(string name)
    {
        IReadOnlyList<DotDocset> matches = List(new[] { name });
        return matches.Count > 0
            ? matches[0]
            : throw new InvalidOperationException($"Docset '{name}' is not installed.");
    }

    public static bool IsUserInstalled(string docsetPath)
    {
        string userRoot = Path.GetFullPath(DocsetSearchPaths.GetUserDocsetDirectory());
        return DocPathResolver.IsWithinRoot(userRoot, docsetPath);
    }

    public static bool IsReadOnlySystemDocset(string docsetPath)
    {
        string full = Path.GetFullPath(docsetPath);
        if (full.StartsWith("/nix/store/", StringComparison.Ordinal)
            || full.StartsWith("/run/current-system/", StringComparison.Ordinal))
        {
            return true;
        }

        try
        {
            var info = new DirectoryInfo(full);
            return info.Exists && info.Attributes.HasFlag(FileAttributes.ReadOnly);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private DotDocset? TryRead(string bundle, string source)
    {
        try
        {
            string plist = DocPathResolver.GetInfoPlistPath(bundle);
            DocsetInfo info = File.Exists(plist)
                ? InfoPlistParser.ParseFile(plist)
                : new DocsetInfo
                {
                    BundleName = Path.GetFileNameWithoutExtension(bundle),
                    BundleIdentifier = Path.GetFileNameWithoutExtension(bundle),
                };

            int count = 0;
            string index = DocPathResolver.GetIndexPath(bundle);
            if (File.Exists(index))
            {
                try
                {
                    count = _indexReader.CountEntries(index);
                }
                catch (Exception)
                {
                    count = 0;
                }
            }

            return new DotDocset
            {
                Name = info.BundleName,
                Identifier = info.BundleIdentifier,
                Family = info.PlatformFamily,
                Path = Path.GetFullPath(bundle),
                EntryCount = count,
                Source = source,
            };
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static IEnumerable<string> EnumerateDocsets(string root)
    {
        if (IsDocsetBundle(root))
        {
            yield return root;
            yield break;
        }

        foreach (string directory in Directory.EnumerateDirectories(root))
        {
            if (IsDocsetBundle(directory))
            {
                yield return directory;
            }
        }
    }

    private static bool IsDocsetBundle(string path)
    {
        return Directory.Exists(path)
            && (path.EndsWith(".docset", StringComparison.OrdinalIgnoreCase)
                || File.Exists(DocPathResolver.GetInfoPlistPath(path)));
    }

    private static bool Matches(DotDocset docset, string name)
    {
        return docset.Name.Equals(name, StringComparison.OrdinalIgnoreCase)
            || docset.Identifier.Equals(name, StringComparison.OrdinalIgnoreCase)
            || Path.GetFileName(docset.Path).Equals(name, StringComparison.OrdinalIgnoreCase)
            || Path.GetFileNameWithoutExtension(docset.Path).Equals(name, StringComparison.OrdinalIgnoreCase);
    }
}
