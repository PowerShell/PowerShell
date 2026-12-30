// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Archive.Models;

namespace DotShell.Archive.Abstractions;

/// <summary>
/// Port for HTTP fetches used by the web crawler. Tests substitute a fake implementation.
/// </summary>
public interface IArchiveHttpClient
{
    ArchiveHttpResponse Send(ArchiveHttpRequest request);
}

public interface IRobotsTxtParser
{
    RobotsTxtRules Parse(string content, string userAgent);

    bool IsAllowed(RobotsTxtRules rules, Uri url);
}

public interface IHtmlAssetExtractor
{
    IReadOnlyList<Uri> ExtractAssets(Uri pageUrl, string html);

    IReadOnlyList<Uri> ExtractLinks(Uri pageUrl, string html);
}

public interface IHtmlLinkRewriter
{
    string Rewrite(Uri pageUrl, string html, IReadOnlyDictionary<string, string> localPaths);
}

/// <summary>
/// Port for archive.org Wayback Availability, CDX, and Save Page Now.
/// </summary>
public interface IWaybackClient
{
    WaybackSnapshot GetAvailability(Uri url);

    IReadOnlyList<WaybackCdxEntry> SearchCdx(Uri url, DateTimeOffset? since, DateTimeOffset? until);

    WaybackSubmitResult SavePageNow(Uri url);
}

/// <summary>
/// Port for invoking bundled archive tools. Tests substitute a mock so no live process runs.
/// </summary>
public interface IArchiveToolRunner
{
    ArchiveToolResult Run(ArchiveToolRequest request);

    bool ExistsOnPath(string fileName);
}

public interface IMediaArchiverStrategy
{
    MediaArchiveKind Kind { get; }

    bool CanHandle(MediaArchiveRequest request);

    MediaArchiveResult Archive(MediaArchiveRequest request, IArchiveToolRunner runner);
}

public interface IDiscInspector
{
    IReadOnlyList<DiscDriveInfo> ListDrives();

    IReadOnlyList<DiscTitleInfo> ListTitles(string drive, int discIndex, int minLengthSeconds);
}

public interface IDiscRipper
{
    DiscArchiveResult Rip(DiscArchiveRequest request);
}
