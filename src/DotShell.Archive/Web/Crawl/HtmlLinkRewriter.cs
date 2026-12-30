// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Text.RegularExpressions;
using DotShell.Archive.Abstractions;

namespace DotShell.Archive.Web.Crawl;

public sealed partial class HtmlLinkRewriter : IHtmlLinkRewriter
{
    public string Rewrite(Uri pageUrl, string html, IReadOnlyDictionary<string, string> localPaths)
    {
        return AttributeRegex().Replace(html, match =>
        {
            string attr = match.Groups[1].Value;
            string quote = match.Groups[2].Value;
            string value = match.Groups[3].Value;
            if (!Uri.TryCreate(pageUrl, value, out Uri? resolved))
            {
                return match.Value;
            }

            string key = resolved.GetLeftPart(UriPartial.Query);
            if (!localPaths.TryGetValue(key, out string? local) && !localPaths.TryGetValue(resolved.AbsoluteUri, out local))
            {
                return match.Value;
            }

            return attr + "=" + quote + local + quote;
        });
    }

    [GeneratedRegex("""(href|src|poster)\s*=\s*(["'])([^"']+)\2""", RegexOptions.IgnoreCase)]
    private static partial Regex AttributeRegex();
}
