// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Text.RegularExpressions;
using DotShell.Archive.Abstractions;

namespace DotShell.Archive.Web.Crawl;

public sealed partial class HtmlAssetExtractor : IHtmlAssetExtractor
{
    public IReadOnlyList<Uri> ExtractAssets(Uri pageUrl, string html)
    {
        var urls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match match in AssetAttributeRegex().Matches(html))
        {
            AddResolved(pageUrl, match.Groups[1].Value, urls);
        }

        foreach (Match match in LinkedAssetRegex().Matches(html))
        {
            AddResolved(pageUrl, match.Groups[1].Value, urls);
        }

        foreach (Match match in SrcSetRegex().Matches(html))
        {
            foreach (string part in match.Groups[1].Value.Split(','))
            {
                string candidate = part.Trim().Split(' ', 2)[0];
                AddResolved(pageUrl, candidate, urls);
            }
        }

        return urls.Select(u => new Uri(u)).ToList();
    }

    public IReadOnlyList<Uri> ExtractLinks(Uri pageUrl, string html)
    {
        var urls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match match in HrefRegex().Matches(html))
        {
            AddResolved(pageUrl, match.Groups[1].Value, urls);
        }

        return urls.Select(u => new Uri(u)).Where(u => u.Scheme is "http" or "https").ToList();
    }

    private static void AddResolved(Uri pageUrl, string value, HashSet<string> urls)
    {
        if (string.IsNullOrWhiteSpace(value)
            || value.StartsWith('#')
            || value.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (Uri.TryCreate(pageUrl, value, out Uri? resolved) && resolved.Scheme is "http" or "https")
        {
            urls.Add(resolved.GetLeftPart(UriPartial.Query));
        }
    }

    [GeneratedRegex("""(?:src|poster|data-src)\s*=\s*["']([^"']+)["']""", RegexOptions.IgnoreCase)]
    private static partial Regex AssetAttributeRegex();

    [GeneratedRegex("""(?:href)\s*=\s*["']([^"']+\.(?:css|js|png|jpe?g|gif|svg|webp|ico|woff2?|ttf|eot)(?:\?[^"']*)?)["']""", RegexOptions.IgnoreCase)]
    private static partial Regex LinkedAssetRegex();

    [GeneratedRegex("""srcset\s*=\s*["']([^"']+)["']""", RegexOptions.IgnoreCase)]
    private static partial Regex SrcSetRegex();

    [GeneratedRegex("""<a\b[^>]*href\s*=\s*["']([^"']+)["']""", RegexOptions.IgnoreCase)]
    private static partial Regex HrefRegex();
}
