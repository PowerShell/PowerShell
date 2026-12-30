// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Docs.Abstractions;
using DotShell.Docs.Infrastructure;
using DotShell.Docs.Services;

namespace DotShell.Docs.Runtime;

/// <summary>
/// Process-wide ports used by cmdlets. Tests replace these implementations.
/// </summary>
public static class DocsRuntime
{
    public static IDocsetCatalogClient CatalogClient { get; set; } = new HttpDocsetCatalogClient();

    public static IDocsetIndexReader IndexReader { get; set; } = new SqliteCliDocsetIndexReader();

    public static IDocsetArchiveExtractor ArchiveExtractor { get; set; } = new SafeDocsetArchiveExtractor();

    public static IDocHtmlRenderer HtmlRenderer { get; set; } = new TerminalDocHtmlRenderer();

    public static IBrowserLauncher BrowserLauncher { get; set; } = new ProcessBrowserLauncher();

    public static IDocsetHttpClient HttpClient { get; set; } = new HttpDocsetHttpClient();

    public static IRobotsTxtParser RobotsTxtParser { get; set; } = new RobotsTxtParser();

    public static IHtmlLinkRewriter LinkRewriter { get; set; } = new HtmlLinkRewriter();

    public static IHtmlSymbolExtractor SymbolExtractor { get; set; } = new HtmlSymbolExtractor();

    public static IDocsetIndexWriter IndexWriter { get; set; } = new SqliteCliDocsetIndexWriter();

    public static IDocsetCrawler CreateCrawler() => new DocsetCrawler(HttpClient, RobotsTxtParser);

    public static IDocsetBuilder CreateBuilder() =>
        new DocsetBuilder(CreateCrawler(), LinkRewriter, SymbolExtractor, IndexWriter, HttpClient);
}
