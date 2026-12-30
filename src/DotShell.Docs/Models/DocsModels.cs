// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Docs.Models;

public sealed class DotDocset
{
    public required string Name { get; init; }
    public required string Identifier { get; init; }
    public string? Family { get; init; }
    public required string Path { get; init; }
    public int EntryCount { get; init; }
    public required string Source { get; init; }
}

public sealed class DotDocsetCatalogEntry
{
    public required string Name { get; init; }
    public string? FeedUrl { get; init; }
    public string? ArchiveUrl { get; init; }
    public string? Version { get; init; }
    public string? Description { get; init; }
}

public sealed class DotDocEntry
{
    public required string Docset { get; init; }
    public required string Name { get; init; }
    public required string Type { get; init; }
    public required string Path { get; init; }
    public required string FullPath { get; init; }
    public string? Anchor { get; init; }
}

public sealed class DocsetInfo
{
    public required string BundleName { get; init; }
    public required string BundleIdentifier { get; init; }
    public string? PlatformFamily { get; init; }
    public string? DashIndexFilePath { get; init; }
}

public sealed class DocsetIndexHit
{
    public required string Name { get; init; }
    public required string Type { get; init; }
    public required string Path { get; init; }
}

public sealed class DocHtmlRenderOptions
{
    public bool Plain { get; init; }
    public bool Raw { get; init; }
    public string? Anchor { get; init; }
}

public sealed class DocsetSearchRoot
{
    public required string Path { get; init; }
    public required string Source { get; init; }
}

public sealed class DocsetBuildResult
{
    public required string Name { get; init; }
    public required string OutputPath { get; init; }
    public int PagesCrawled { get; init; }
    public int EntriesIndexed { get; init; }
    public int AssetsSaved { get; init; }
    public IReadOnlyList<string> Errors { get; init; } = Array.Empty<string>();
    public TimeSpan Duration { get; init; }
}

public sealed class DocsetBuildRequest
{
    public required Uri Url { get; init; }
    public required string Name { get; init; }
    public string? Identifier { get; init; }
    public string? PlatformFamily { get; init; }
    public required string OutputDirectory { get; init; }
    public int MaxDepth { get; init; } = 3;
    public int MaxPages { get; init; } = 500;
    public IReadOnlyList<string> IncludePatterns { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> ExcludePatterns { get; init; } = Array.Empty<string>();
    public int Concurrency { get; init; } = 4;
    public int DelayMs { get; init; } = 100;
    public bool IgnoreRobotsTxt { get; init; }
    public bool IncludeAssets { get; init; }
    public bool Force { get; init; }
}

public sealed class HttpFetchResult
{
    public required Uri Uri { get; init; }
    public int StatusCode { get; init; }
    public string ContentType { get; init; } = string.Empty;
    public byte[] Body { get; init; } = Array.Empty<byte>();
    public string Text => System.Text.Encoding.UTF8.GetString(Body);
}

public sealed class HtmlSymbol
{
    public required string Name { get; init; }
    public required string Type { get; init; }
    public required string Path { get; init; }
}

public sealed class CrawlPage
{
    public required Uri Url { get; init; }
    public required string RelativePath { get; init; }
    public required string Html { get; init; }
    public int Depth { get; init; }
}
