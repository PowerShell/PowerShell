// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Diagnostics;
using DotShell.Docs.Abstractions;
using DotShell.Docs.Infrastructure;
using DotShell.Docs.Models;
using DotShell.Docs.Parsing;
using DotShell.Docs.Runtime;

namespace DotShell.Docs.Services;

public sealed class DocsetBuilder : IDocsetBuilder
{
    private readonly IDocsetCrawler _crawler;
    private readonly IHtmlLinkRewriter _rewriter;
    private readonly IHtmlSymbolExtractor _extractor;
    private readonly IDocsetIndexWriter _indexWriter;
    private readonly IDocsetHttpClient _http;

    public DocsetBuilder(
        IDocsetCrawler crawler,
        IHtmlLinkRewriter rewriter,
        IHtmlSymbolExtractor extractor,
        IDocsetIndexWriter indexWriter,
        IDocsetHttpClient http)
    {
        _crawler = crawler;
        _rewriter = rewriter;
        _extractor = extractor;
        _indexWriter = indexWriter;
        _http = http;
    }

    public DocsetBuildResult Build(DocsetBuildRequest request, Action<int, string>? progress = null)
    {
        var stopwatch = Stopwatch.StartNew();
        bool defaultStore = IsDefaultUserStore(request.OutputDirectory);
        if (defaultStore)
        {
            ImperativeInstallPolicy.EnsureAllowed();
        }

        string bundleName = request.Name.EndsWith(".docset", StringComparison.OrdinalIgnoreCase)
            ? request.Name
            : request.Name + ".docset";
        string bundlePath = Path.Combine(request.OutputDirectory, bundleName);
        if (Directory.Exists(bundlePath))
        {
            if (!request.Force)
            {
                throw new InvalidOperationException($"Docset '{bundlePath}' already exists. Use -Force to overwrite it.");
            }

            Directory.Delete(bundlePath, recursive: true);
        }

        string documents = Path.Combine(bundlePath, "Contents", "Resources", "Documents");
        Directory.CreateDirectory(documents);

        CrawlResult crawl = _crawler.Crawl(request, progress);
        var errors = new List<string>(crawl.Errors);
        var urlMap = crawl.Pages.ToDictionary(
            page => UrlPathMapper.CanonicalKey(page.Url),
            page => page.RelativePath,
            StringComparer.OrdinalIgnoreCase);

        var symbols = new List<HtmlSymbol>();
        foreach (CrawlPage page in crawl.Pages)
        {
            string rewritten = _rewriter.Rewrite(page.Html, page.Url, urlMap);
            string target = Path.Combine(documents, page.RelativePath.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllText(target, rewritten);
            symbols.AddRange(_extractor.Extract(rewritten, page.RelativePath));
        }

        int assetsSaved = 0;
        if (request.IncludeAssets)
        {
            foreach (string assetUrl in crawl.AssetUrls)
            {
                try
                {
                    var uri = new Uri(assetUrl);
                    HttpFetchResult response = _http.Get(uri);
                    if (response.StatusCode < 200 || response.StatusCode >= 300)
                    {
                        errors.Add($"HTTP {response.StatusCode} for asset {assetUrl}");
                        continue;
                    }

                    string relative = UrlPathMapper.ToRelativeFilePath(uri);
                    if (!Path.HasExtension(relative))
                    {
                        relative = uri.AbsolutePath.TrimStart('/');
                    }

                    string target = Path.Combine(documents, relative.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.WriteAllBytes(target, response.Body);
                    assetsSaved++;
                }
                catch (Exception ex)
                {
                    errors.Add($"asset {assetUrl}: {ex.Message}");
                }
            }
        }

        string identifier = string.IsNullOrWhiteSpace(request.Identifier)
            ? InfoPlistWriter.DeriveIdentifier(request.Name)
            : request.Identifier;
        string family = string.IsNullOrWhiteSpace(request.PlatformFamily)
            ? identifier
            : request.PlatformFamily;
        string indexFile = crawl.Pages.Count > 0 ? crawl.Pages[0].RelativePath : "index.html";

        string plistPath = Path.Combine(bundlePath, "Contents", "Info.plist");
        Directory.CreateDirectory(Path.GetDirectoryName(plistPath)!);
        File.WriteAllText(plistPath, InfoPlistWriter.Write(request.Name, identifier, family, indexFile));

        string indexPath = Path.Combine(bundlePath, "Contents", "Resources", "docSet.dsidx");
        _indexWriter.Write(indexPath, symbols);

        stopwatch.Stop();
        return new DocsetBuildResult
        {
            Name = request.Name,
            OutputPath = Path.GetFullPath(bundlePath),
            PagesCrawled = crawl.Pages.Count,
            EntriesIndexed = symbols.Count,
            AssetsSaved = assetsSaved,
            Errors = errors,
            Duration = stopwatch.Elapsed,
        };
    }

    public static bool IsDefaultUserStore(string outputDirectory)
    {
        string user = Path.GetFullPath(DocsetSearchPaths.GetUserDocsetDirectory());
        string output = Path.GetFullPath(outputDirectory);
        return string.Equals(user.TrimEnd(Path.DirectorySeparatorChar), output.TrimEnd(Path.DirectorySeparatorChar), StringComparison.Ordinal);
    }
}
