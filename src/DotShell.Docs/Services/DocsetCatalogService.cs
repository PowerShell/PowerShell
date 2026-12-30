// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Docs.Abstractions;
using DotShell.Docs.Models;
using DotShell.Docs.Parsing;
using DotShell.Docs.Runtime;

namespace DotShell.Docs.Services;

public sealed class DocsetCatalogService
{
    public const string DefaultCatalogUrl = "https://zealusercontributions.vercel.app/api/docsets";

    private readonly IDocsetCatalogClient _client;

    public DocsetCatalogService(IDocsetCatalogClient client)
    {
        _client = client;
    }

    public IReadOnlyList<DotDocsetCatalogEntry> Find(string? query, string? feedUrl)
    {
        var entries = new List<DotDocsetCatalogEntry>();
        foreach (string url in ResolveFeedUrls(feedUrl))
        {
            string content = _client.DownloadString(new Uri(url, UriKind.Absolute));
            IReadOnlyList<DotDocsetCatalogEntry> parsed = CatalogFeedParser.Parse(content, url);
            foreach (DotDocsetCatalogEntry entry in parsed)
            {
                entries.Add(ResolveArchiveIfNeeded(entry));
            }
        }

        IEnumerable<DotDocsetCatalogEntry> filtered = entries;
        if (!string.IsNullOrWhiteSpace(query))
        {
            filtered = filtered.Where(entry =>
                entry.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                || (entry.Description?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        return filtered
            .GroupBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public DotDocsetCatalogEntry ResolveByName(string name)
    {
        IReadOnlyList<DotDocsetCatalogEntry> found = Find(name, feedUrl: null);
        DotDocsetCatalogEntry? match = found.FirstOrDefault(entry => entry.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            ?? (found.Count > 0 ? found[0] : null);

        if (match is null)
        {
            throw new InvalidOperationException($"No catalog entry matched '{name}'.");
        }

        return ResolveArchiveIfNeeded(match);
    }

    private DotDocsetCatalogEntry ResolveArchiveIfNeeded(DotDocsetCatalogEntry entry)
    {
        if (!string.IsNullOrWhiteSpace(entry.ArchiveUrl) || string.IsNullOrWhiteSpace(entry.FeedUrl))
        {
            return entry;
        }

        if (!entry.FeedUrl.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)
            && !entry.FeedUrl.Contains("/feeds/", StringComparison.OrdinalIgnoreCase))
        {
            return entry;
        }

        try
        {
            string xml = _client.DownloadString(new Uri(entry.FeedUrl, UriKind.Absolute));
            IReadOnlyList<DotDocsetCatalogEntry> parsed = CatalogFeedParser.Parse(xml, entry.FeedUrl);
            DotDocsetCatalogEntry? resolved = parsed.Count > 0 ? parsed[0] : null;
            if (resolved is null)
            {
                return entry;
            }

            return new DotDocsetCatalogEntry
            {
                Name = entry.Name,
                FeedUrl = entry.FeedUrl,
                ArchiveUrl = resolved.ArchiveUrl ?? entry.ArchiveUrl,
                Version = resolved.Version ?? entry.Version,
                Description = entry.Description ?? resolved.Description,
            };
        }
        catch (Exception)
        {
            return entry;
        }
    }

    private static IEnumerable<string> ResolveFeedUrls(string? feedUrl)
    {
        if (!string.IsNullOrWhiteSpace(feedUrl))
        {
            yield return feedUrl;
            yield break;
        }

        yield return DefaultCatalogUrl;
        foreach (string extra in DocsetSearchPaths.GetExtraFeedUrls())
        {
            yield return extra;
        }
    }
}
