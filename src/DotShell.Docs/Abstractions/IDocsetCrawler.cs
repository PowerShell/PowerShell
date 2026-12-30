// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Docs.Models;

namespace DotShell.Docs.Abstractions;

/// <summary>
/// Port for crawling a documentation site into in-memory pages.
/// </summary>
public interface IDocsetCrawler
{
    CrawlResult Crawl(DocsetBuildRequest request, Action<int, string>? progress = null);
}

public sealed class CrawlResult
{
    public IReadOnlyList<CrawlPage> Pages { get; init; } = Array.Empty<CrawlPage>();
    public IReadOnlyList<string> AssetUrls { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> Errors { get; init; } = Array.Empty<string>();
}
