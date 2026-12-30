// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Archive.Abstractions;
using DotShell.Archive.Web.Crawl;
using DotShell.Archive.Web.Wayback;

namespace DotShell.Archive.Runtime;

/// <summary>
/// Process-wide ports used by cmdlets. Tests replace these with fakes.
/// </summary>
public static class ArchiveRuntime
{
    public static IArchiveHttpClient HttpClient { get; set; } = new HttpArchiveClient();

    public static IRobotsTxtParser RobotsTxtParser { get; set; } = new RobotsTxtParser();

    public static IHtmlAssetExtractor HtmlAssetExtractor { get; set; } = new HtmlAssetExtractor();

    public static IHtmlLinkRewriter HtmlLinkRewriter { get; set; } = new HtmlLinkRewriter();

    public static IWaybackClient WaybackClient { get; set; } = new WaybackClient(new HttpArchiveClient());

    public static IArchiveToolRunner ToolRunner { get; set; } = new ProcessArchiveToolRunner();
}
