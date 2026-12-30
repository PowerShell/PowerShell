// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Docs.Abstractions;
using DotShell.Docs.Models;
using DotShell.Docs.Parsing;

namespace DotShell.Docs.Services;

public sealed class DocsetOpenService
{
    private readonly DocsetSearchService _search;
    private readonly IDocHtmlRenderer _renderer;
    private readonly IBrowserLauncher _browser;

    public DocsetOpenService(DocsetSearchService search, IDocHtmlRenderer renderer, IBrowserLauncher browser)
    {
        _search = search;
        _renderer = renderer;
        _browser = browser;
    }

    public DotDocEntry Resolve(DotDocEntry? entry, string? query, string? docset)
    {
        if (entry is not null)
        {
            return entry;
        }

        if (string.IsNullOrWhiteSpace(query))
        {
            throw new InvalidOperationException("Open-DotDoc requires a pipeline DotDocEntry or -Query.");
        }

        string[]? docsets = string.IsNullOrWhiteSpace(docset) ? null : new[] { docset };
        IReadOnlyList<DotDocEntry> hits = _search.Search(query, docsets, types: null, limit: 1);
        return hits.Count > 0
            ? hits[0]
            : throw new InvalidOperationException($"No documentation entry matched '{query}'.");
    }

    public string Open(DotDocEntry entry, bool browser, bool raw, bool plain)
    {
        if (browser)
        {
            _browser.Open(DocPathResolver.ToFileUri(entry.FullPath, entry.Anchor));
            return DocPathResolver.ToFileUri(entry.FullPath, entry.Anchor);
        }

        if (!File.Exists(entry.FullPath))
        {
            throw new FileNotFoundException($"Documentation file was not found for '{entry.Name}'.", entry.FullPath);
        }

        string html = File.ReadAllText(entry.FullPath);
        return _renderer.Render(html, new DocHtmlRenderOptions
        {
            Raw = raw,
            Plain = plain,
            Anchor = entry.Anchor,
        });
    }
}
