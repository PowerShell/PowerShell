// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Text;
using System.Text.RegularExpressions;
using DotShell.Archive.Abstractions;
using DotShell.Archive.Models;

namespace DotShell.Archive.Web.Crawl;

public sealed class CrawledResource
{
    public required Uri Url { get; init; }

    public required ArchiveHttpResponse Response { get; init; }

    public required int Depth { get; init; }

    public bool IsAsset { get; init; }
}

public sealed class WebCrawler
{
    private readonly IArchiveHttpClient _http;
    private readonly IRobotsTxtParser _robots;
    private readonly IHtmlAssetExtractor _extractor;

    public WebCrawler(IArchiveHttpClient http, IRobotsTxtParser robots, IHtmlAssetExtractor extractor)
    {
        _http = http;
        _robots = robots;
        _extractor = extractor;
    }

    public IReadOnlyList<CrawledResource> Crawl(WebArchiveOptions options, List<string> errors)
    {
        var results = new List<CrawledResource>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var robotsCache = new Dictionary<string, RobotsTxtRules>(StringComparer.OrdinalIgnoreCase);
        var queue = new Queue<(Uri Url, int Depth, bool Asset)>();
        var seedHosts = new HashSet<string>(options.Urls.Select(u => u.Host), StringComparer.OrdinalIgnoreCase);
        long totalBytes = 0;
        int pages = 0;

        foreach (Uri url in options.Urls)
        {
            queue.Enqueue((url, 0, false));
        }

        while (queue.Count > 0)
        {
            (Uri url, int depth, bool asset) = queue.Dequeue();
            string key = url.GetLeftPart(UriPartial.Query);
            if (!seen.Add(key))
            {
                continue;
            }

            if (!HostAllowed(url, options, seedHosts))
            {
                continue;
            }

            if (!PatternAllowed(url, options))
            {
                continue;
            }

            if (!asset && pages >= options.MaxPages)
            {
                continue;
            }

            if (!options.IgnoreRobotsTxt && !IsAllowedByRobots(url, options.UserAgent, robotsCache))
            {
                continue;
            }

            ArchiveHttpResponse response;
            try
            {
                if (options.DelayMs > 0 && results.Count > 0)
                {
                    Thread.Sleep(options.DelayMs);
                }

                response = _http.Send(new ArchiveHttpRequest { Url = url, UserAgent = options.UserAgent });
            }
            catch (Exception ex)
            {
                errors.Add($"{url}: {ex.Message}");
                continue;
            }

            totalBytes += response.Body.Length;
            if (options.MaxBytes is long maxBytes && totalBytes > maxBytes)
            {
                errors.Add($"MaxBytes {maxBytes} exceeded.");
                break;
            }

            results.Add(new CrawledResource
            {
                Url = url,
                Response = response,
                Depth = depth,
                IsAsset = asset,
            });

            if (!asset)
            {
                pages++;
            }

            bool html = response.ContentType.Contains("html", StringComparison.OrdinalIgnoreCase);
            if (!html)
            {
                continue;
            }

            string text = Encoding.UTF8.GetString(response.Body);
            if (options.IncludeAssets)
            {
                foreach (Uri assetUrl in _extractor.ExtractAssets(url, text))
                {
                    queue.Enqueue((assetUrl, depth, true));
                }
            }

            if (!asset && depth < options.MaxDepth)
            {
                foreach (Uri link in _extractor.ExtractLinks(url, text))
                {
                    queue.Enqueue((link, depth + 1, false));
                }
            }
        }

        return results;
    }

    private bool IsAllowedByRobots(Uri url, string userAgent, Dictionary<string, RobotsTxtRules> cache)
    {
        string origin = url.GetLeftPart(UriPartial.Authority);
        if (!cache.TryGetValue(origin, out RobotsTxtRules? rules))
        {
            try
            {
                var robotsUrl = new Uri(origin + "/robots.txt");
                ArchiveHttpResponse response = _http.Send(new ArchiveHttpRequest { Url = robotsUrl, UserAgent = userAgent });
                rules = response.StatusCode >= 400
                    ? new RobotsTxtRules()
                    : _robots.Parse(Encoding.UTF8.GetString(response.Body), userAgent);
            }
            catch
            {
                rules = new RobotsTxtRules();
            }

            cache[origin] = rules;
        }

        return _robots.IsAllowed(rules, url);
    }

    internal static bool HostAllowed(Uri url, WebArchiveOptions options, HashSet<string> seedHosts)
    {
        if (options.AllowedDomains.Count > 0)
        {
            return options.AllowedDomains.Any(domain =>
                url.Host.Equals(domain, StringComparison.OrdinalIgnoreCase)
                || url.Host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase));
        }

        if (options.SpanHosts)
        {
            return true;
        }

        return seedHosts.Contains(url.Host);
    }

    internal static bool PatternAllowed(Uri url, WebArchiveOptions options)
    {
        string value = url.AbsoluteUri;
        if (!string.IsNullOrEmpty(options.IncludePattern) && !Regex.IsMatch(value, options.IncludePattern))
        {
            return false;
        }

        if (!string.IsNullOrEmpty(options.ExcludePattern) && Regex.IsMatch(value, options.ExcludePattern))
        {
            return false;
        }

        return true;
    }
}
