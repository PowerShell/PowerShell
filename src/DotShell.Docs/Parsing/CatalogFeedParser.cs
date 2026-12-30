// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Text.Json;
using System.Xml.Linq;
using DotShell.Docs.Models;

namespace DotShell.Docs.Parsing;

public static class CatalogFeedParser
{
    public static IReadOnlyList<DotDocsetCatalogEntry> Parse(string content, string? feedUrl = null)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return Array.Empty<DotDocsetCatalogEntry>();
        }

        string trimmed = content.TrimStart();
        if (trimmed.StartsWith('{') || trimmed.StartsWith('['))
        {
            return ParseJson(trimmed, feedUrl);
        }

        return ParseXml(trimmed, feedUrl);
    }

    public static IReadOnlyList<DotDocsetCatalogEntry> ParseJson(string json, string? feedUrl = null)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;
        var entries = new List<DotDocsetCatalogEntry>();

        if (root.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in root.EnumerateArray())
            {
                DotDocsetCatalogEntry? entry = FromJsonObject(item, feedUrl);
                if (entry is not null)
                {
                    entries.Add(entry);
                }
            }

            return entries;
        }

        if (root.ValueKind == JsonValueKind.Object)
        {
            if (root.TryGetProperty("docsets", out JsonElement docsets) && docsets.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in docsets.EnumerateArray())
                {
                    DotDocsetCatalogEntry? entry = FromJsonObject(item, feedUrl);
                    if (entry is not null)
                    {
                        entries.Add(entry);
                    }
                }

                return entries;
            }

            DotDocsetCatalogEntry? single = FromJsonObject(root, feedUrl);
            if (single is not null)
            {
                entries.Add(single);
            }
        }

        return entries;
    }

    public static IReadOnlyList<DotDocsetCatalogEntry> ParseXml(string xml, string? feedUrl = null)
    {
        XDocument document = XDocument.Parse(xml);
        XElement root = document.Root ?? throw new InvalidDataException("Catalog XML has no root element.");
        var entries = new List<DotDocsetCatalogEntry>();

        if (root.Name.LocalName.Equals("entry", StringComparison.OrdinalIgnoreCase))
        {
            entries.Add(FromKapeliEntry(root, feedUrl, GuessNameFromFeed(feedUrl)));
            return entries;
        }

        foreach (XElement entry in root.Descendants().Where(e => e.Name.LocalName.Equals("entry", StringComparison.OrdinalIgnoreCase)))
        {
            string? name = ChildValue(entry, "name") ?? ChildValue(entry, "title") ?? GuessNameFromFeed(feedUrl);
            entries.Add(FromKapeliEntry(entry, feedUrl, name));
        }

        if (entries.Count == 0)
        {
            foreach (XElement docset in root.Descendants().Where(e =>
                         e.Name.LocalName.Equals("docset", StringComparison.OrdinalIgnoreCase)
                         || e.Name.LocalName.Equals("item", StringComparison.OrdinalIgnoreCase)))
            {
                string? name = ChildValue(docset, "name") ?? ChildValue(docset, "title") ?? docset.Attribute("name")?.Value;
                if (string.IsNullOrWhiteSpace(name))
                {
                    continue;
                }

                entries.Add(new DotDocsetCatalogEntry
                {
                    Name = name,
                    FeedUrl = ChildValue(docset, "feed") ?? ChildValue(docset, "url") ?? feedUrl,
                    ArchiveUrl = ChildValue(docset, "archive") ?? ChildValue(docset, "download"),
                    Version = ChildValue(docset, "version"),
                    Description = ChildValue(docset, "description"),
                });
            }
        }

        return entries;
    }

    private static DotDocsetCatalogEntry FromKapeliEntry(XElement entry, string? feedUrl, string? name)
    {
        string[] urls = entry.Elements().Where(e => e.Name.LocalName.Equals("url", StringComparison.OrdinalIgnoreCase))
            .Select(e => e.Value.Trim())
            .Where(v => v.Length > 0)
            .ToArray();

        return new DotDocsetCatalogEntry
        {
            Name = name ?? "unknown",
            FeedUrl = feedUrl,
            ArchiveUrl = urls.FirstOrDefault(),
            Version = ChildValue(entry, "version"),
            Description = ChildValue(entry, "description") ?? ChildValue(entry, "other"),
        };
    }

    private static DotDocsetCatalogEntry? FromJsonObject(JsonElement item, string? feedUrl)
    {
        if (item.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        string? name = GetString(item, "name") ?? GetString(item, "title") ?? GetString(item, "id");
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        string? archive = GetString(item, "archive") ?? GetString(item, "archiveUrl") ?? GetString(item, "download");
        string? feed = GetString(item, "feed") ?? GetString(item, "feedUrl") ?? GetString(item, "url") ?? feedUrl;
        if (item.TryGetProperty("urls", out JsonElement urls) && urls.ValueKind == JsonValueKind.Array)
        {
            string? first = urls.EnumerateArray().Select(e => e.GetString()).FirstOrDefault(s => !string.IsNullOrWhiteSpace(s));
            feed ??= first;
            if (first is not null && first.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
            {
                feed = first;
            }
            else
            {
                archive ??= first;
            }
        }

        return new DotDocsetCatalogEntry
        {
            Name = name,
            FeedUrl = feed,
            ArchiveUrl = archive,
            Version = GetString(item, "version"),
            Description = GetString(item, "description") ?? GetString(item, "title"),
        };
    }

    private static string? GetString(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    }

    private static string? ChildValue(XElement parent, string localName)
    {
        return parent.Elements().FirstOrDefault(e => e.Name.LocalName.Equals(localName, StringComparison.OrdinalIgnoreCase))?.Value.Trim();
    }

    private static string? GuessNameFromFeed(string? feedUrl)
    {
        if (string.IsNullOrWhiteSpace(feedUrl))
        {
            return null;
        }

        try
        {
            string file = Path.GetFileNameWithoutExtension(new Uri(feedUrl).AbsolutePath);
            return string.IsNullOrWhiteSpace(file) ? null : file;
        }
        catch (UriFormatException)
        {
            return Path.GetFileNameWithoutExtension(feedUrl);
        }
    }
}
