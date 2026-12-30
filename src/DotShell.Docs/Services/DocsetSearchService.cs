// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Docs.Abstractions;
using DotShell.Docs.Models;
using DotShell.Docs.Parsing;

namespace DotShell.Docs.Services;

public sealed class DocsetSearchService
{
    private readonly IDocsetIndexReader _indexReader;
    private readonly DocsetDiscoveryService _discovery;

    public DocsetSearchService(IDocsetIndexReader indexReader, DocsetDiscoveryService discovery)
    {
        _indexReader = indexReader;
        _discovery = discovery;
    }

    public IReadOnlyList<DotDocEntry> Search(string query, IReadOnlyList<string>? docsets, IReadOnlyList<string>? types, int limit)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return Array.Empty<DotDocEntry>();
        }

        int take = limit <= 0 ? 50 : limit;
        IReadOnlyList<DotDocset> installed = _discovery.List(docsets);
        var entries = new List<DotDocEntry>();

        foreach (DotDocset docset in installed)
        {
            string index = DocPathResolver.GetIndexPath(docset.Path);
            if (!File.Exists(index))
            {
                continue;
            }

            DocsetInfo info = File.Exists(DocPathResolver.GetInfoPlistPath(docset.Path))
                ? InfoPlistParser.ParseFile(DocPathResolver.GetInfoPlistPath(docset.Path))
                : new DocsetInfo { BundleName = docset.Name, BundleIdentifier = docset.Identifier, PlatformFamily = docset.Family };

            foreach (DocsetIndexHit hit in _indexReader.Search(index, query, types, take))
            {
                (string relative, string? anchor) = DocPathResolver.SplitPathAndAnchor(hit.Path);
                string fullPath;
                try
                {
                    fullPath = DocPathResolver.ResolveFullPath(docset.Path, info, hit.Path);
                }
                catch (Exception)
                {
                    continue;
                }

                entries.Add(new DotDocEntry
                {
                    Docset = docset.Name,
                    Name = hit.Name,
                    Type = hit.Type,
                    Path = relative,
                    FullPath = fullPath,
                    Anchor = anchor,
                });
            }
        }

        return entries
            .Select(entry => (entry, score: Score(entry.Name, query)))
            .OrderBy(pair => pair.score)
            .ThenBy(pair => pair.entry.Name.Length)
            .ThenBy(pair => pair.entry.Docset, StringComparer.OrdinalIgnoreCase)
            .Select(pair => pair.entry)
            .Take(take)
            .ToArray();
    }

    private static int Score(string name, string query)
    {
        if (name.Equals(query, StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }

        if (name.StartsWith(query, StringComparison.OrdinalIgnoreCase))
        {
            return 1;
        }

        return name.Contains(query, StringComparison.OrdinalIgnoreCase) ? 2 : 3;
    }
}
