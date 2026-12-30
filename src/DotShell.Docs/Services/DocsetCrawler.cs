// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using DotShell.Docs.Abstractions;
using DotShell.Docs.Infrastructure;
using DotShell.Docs.Models;

namespace DotShell.Docs.Services;

public sealed class DocsetCrawler : IDocsetCrawler
{
    private static readonly Regex HrefRegex = new(
        @"\b(?:href|src)\s*=\s*[""']([^""']+)[""']",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly IDocsetHttpClient _http;
    private readonly IRobotsTxtParser _robotsParser;

    public DocsetCrawler(IDocsetHttpClient http, IRobotsTxtParser robotsParser)
    {
        _http = http;
        _robotsParser = robotsParser;
    }

    public CrawlResult Crawl(DocsetBuildRequest request, Action<int, string>? progress = null)
    {
        var errors = new ConcurrentBag<string>();
        var pages = new ConcurrentDictionary<string, CrawlPage>(StringComparer.OrdinalIgnoreCase);
        var assets = new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);
        IRobotsTxtRules robots = LoadRobots(request, errors);

        var queue = new ConcurrentQueue<(Uri Url, int Depth)>();
        var seen = new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);
        Uri start = Normalize(request.Url);
        queue.Enqueue((start, 0));
        seen[UrlPathMapper.CanonicalKey(start)] = 0;

        int concurrency = Math.Max(1, request.Concurrency);
        int maxPages = Math.Max(1, request.MaxPages);
        Regex[] includes = Compile(request.IncludePatterns);
        Regex[] excludes = Compile(request.ExcludePatterns);

        while (!queue.IsEmpty && pages.Count < maxPages)
        {
            var batch = new List<(Uri Url, int Depth)>();
            while (batch.Count < concurrency && pages.Count + batch.Count < maxPages && queue.TryDequeue(out var item))
            {
                batch.Add(item);
            }

            if (batch.Count == 0)
            {
                break;
            }

            Parallel.ForEach(batch, new ParallelOptions { MaxDegreeOfParallelism = concurrency }, item =>
            {
                try
                {
                    if (!robots.IsAllowed(item.Url))
                    {
                        return;
                    }

                    if (request.DelayMs > 0)
                    {
                        Thread.Sleep(request.DelayMs);
                    }

                    HttpFetchResult response = _http.Get(item.Url);
                    if (response.StatusCode < 200 || response.StatusCode >= 300)
                    {
                        errors.Add($"HTTP {response.StatusCode} for {item.Url}");
                        return;
                    }

                    if (!IsHtml(response))
                    {
                        if (request.IncludeAssets)
                        {
                            assets[item.Url.ToString()] = 0;
                        }

                        return;
                    }

                    string relative = UrlPathMapper.ToRelativeFilePath(item.Url);
                    pages[UrlPathMapper.CanonicalKey(item.Url)] = new CrawlPage
                    {
                        Url = item.Url,
                        RelativePath = relative,
                        Html = response.Text,
                        Depth = item.Depth,
                    };
                    progress?.Invoke(pages.Count, item.Url.ToString());

                    if (item.Depth >= request.MaxDepth)
                    {
                        CollectAssets(request, item.Url, response.Text, assets);
                        return;
                    }

                    foreach (string link in ExtractLinks(response.Text))
                    {
                        if (!Uri.TryCreate(item.Url, link, out Uri? resolved) || resolved is null)
                        {
                            continue;
                        }

                        resolved = Normalize(resolved);
                        if (!IsInScope(request.Url, resolved, includes, excludes))
                        {
                            if (request.IncludeAssets && UrlPathMapper.IsSameOrigin(request.Url, resolved) && IsAsset(resolved))
                            {
                                assets[resolved.ToString()] = 0;
                            }

                            continue;
                        }

                        if (IsAsset(resolved))
                        {
                            if (request.IncludeAssets)
                            {
                                assets[resolved.ToString()] = 0;
                            }

                            continue;
                        }

                        string key = UrlPathMapper.CanonicalKey(resolved);
                        if (seen.TryAdd(key, 0))
                        {
                            queue.Enqueue((resolved, item.Depth + 1));
                        }
                    }
                }
                catch (Exception ex)
                {
                    errors.Add($"{item.Url}: {ex.Message}");
                }
            });
        }

        return new CrawlResult
        {
            Pages = pages.Values.OrderBy(p => p.RelativePath, StringComparer.OrdinalIgnoreCase).ToArray(),
            AssetUrls = assets.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToArray(),
            Errors = errors.ToArray(),
        };
    }

    internal static bool IsInScope(Uri start, Uri candidate, IReadOnlyList<Regex> includes, IReadOnlyList<Regex> excludes)
    {
        if (!UrlPathMapper.IsWithinPrefix(start, candidate))
        {
            return false;
        }

        string value = candidate.ToString();
        if (excludes.Any(regex => regex.IsMatch(value)))
        {
            return false;
        }

        return includes.Count == 0 || includes.Any(regex => regex.IsMatch(value));
    }

    private IRobotsTxtRules LoadRobots(DocsetBuildRequest request, ConcurrentBag<string> errors)
    {
        if (request.IgnoreRobotsTxt)
        {
            return new AllowAllRobots();
        }

        try
        {
            var robotsUri = new Uri(request.Url, "/robots.txt");
            HttpFetchResult response = _http.Get(robotsUri);
            if (response.StatusCode >= 200 && response.StatusCode < 300)
            {
                return _robotsParser.Parse(response.Text);
            }
        }
        catch (Exception ex)
        {
            errors.Add("robots.txt: " + ex.Message);
        }

        return new AllowAllRobots();
    }

    private static void CollectAssets(DocsetBuildRequest request, Uri pageUrl, string html, ConcurrentDictionary<string, byte> assets)
    {
        if (!request.IncludeAssets)
        {
            return;
        }

        foreach (string link in ExtractLinks(html))
        {
            if (Uri.TryCreate(pageUrl, link, out Uri? resolved)
                && UrlPathMapper.IsSameOrigin(request.Url, resolved)
                && IsAsset(resolved))
            {
                assets[resolved.ToString()] = 0;
            }
        }
    }

    private static IEnumerable<string> ExtractLinks(string html)
    {
        foreach (Match match in HrefRegex.Matches(html))
        {
            yield return match.Groups[1].Value;
        }
    }

    private static bool IsHtml(HttpFetchResult response)
    {
        if (response.ContentType.Contains("html", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        string path = response.Uri.AbsolutePath;
        return string.IsNullOrEmpty(response.ContentType)
            && (path.EndsWith('/') || path.EndsWith(".html", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".htm", StringComparison.OrdinalIgnoreCase) || !Path.HasExtension(path));
    }

    private static bool IsAsset(Uri uri)
    {
        string ext = Path.GetExtension(uri.AbsolutePath);
        return ext is ".css" or ".js" or ".png" or ".jpg" or ".jpeg" or ".gif" or ".svg" or ".webp" or ".ico" or ".woff" or ".woff2";
    }

    private static Uri Normalize(Uri uri)
    {
        var builder = new UriBuilder(uri) { Fragment = string.Empty };
        return builder.Uri;
    }

    private static Regex[] Compile(IReadOnlyList<string> patterns)
    {
        return patterns.Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => new Regex(p, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            .ToArray();
    }

    private sealed class AllowAllRobots : IRobotsTxtRules
    {
        public bool IsAllowed(Uri uri) => true;
    }
}
