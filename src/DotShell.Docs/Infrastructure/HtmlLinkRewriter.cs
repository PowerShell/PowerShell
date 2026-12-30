// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Text.RegularExpressions;
using DotShell.Docs.Abstractions;
using DotShell.Docs.Parsing;

namespace DotShell.Docs.Infrastructure;

public sealed class HtmlLinkRewriter : IHtmlLinkRewriter
{
    private static readonly Regex AttrRegex = new(
        @"(?<attr>href|src)\s*=\s*(?<quote>[""'])(?<url>.*?)(\k<quote>)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public string Rewrite(string html, Uri pageUrl, IReadOnlyDictionary<string, string> urlToRelativePath)
    {
        string pageRelative = UrlPathMapper.ToRelativeFilePath(pageUrl);
        return AttrRegex.Replace(html, match =>
        {
            string original = match.Groups["url"].Value;
            if (string.IsNullOrWhiteSpace(original)
                || original.StartsWith('#')
                || original.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)
                || original.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase)
                || original.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                return match.Value;
            }

            if (!Uri.TryCreate(pageUrl, original, out Uri? resolved))
            {
                return match.Value;
            }

            string key = UrlPathMapper.CanonicalKey(resolved);
            if (!urlToRelativePath.TryGetValue(key, out string? targetRelative))
            {
                return match.Value;
            }

            string relative = UrlPathMapper.MakeRelative(pageRelative, targetRelative);
            if (!string.IsNullOrEmpty(resolved.Fragment))
            {
                relative += resolved.Fragment;
            }

            return $"{match.Groups["attr"].Value}={match.Groups["quote"].Value}{relative}{match.Groups["quote"].Value}";
        });
    }
}

public static class UrlPathMapper
{
    public static string CanonicalKey(Uri uri)
    {
        var builder = new UriBuilder(uri) { Fragment = string.Empty };
        string path = builder.Path;
        if (string.IsNullOrEmpty(path) || path.EndsWith('/'))
        {
            path = path.TrimEnd('/') + "/index.html";
        }
        else if (!Path.HasExtension(path))
        {
            path += "/index.html";
        }

        builder.Path = path;
        builder.Query = string.Empty;
        return builder.Uri.GetLeftPart(UriPartial.Path).TrimEnd('/');
    }

    public static string ToRelativeFilePath(Uri uri)
    {
        string path = uri.AbsolutePath;
        if (string.IsNullOrEmpty(path) || path.EndsWith('/'))
        {
            path += "index.html";
        }
        else if (!Path.HasExtension(path))
        {
            path = path.TrimEnd('/') + "/index.html";
        }

        return path.TrimStart('/');
    }

    public static string MakeRelative(string fromFile, string toFile)
    {
        string fromDir = Path.GetDirectoryName(fromFile.Replace('/', Path.DirectorySeparatorChar)) ?? string.Empty;
        string relative = Path.GetRelativePath(
            string.IsNullOrEmpty(fromDir) ? "." : fromDir,
            toFile.Replace('/', Path.DirectorySeparatorChar));
        return relative.Replace('\\', '/');
    }

    public static bool IsSameOrigin(Uri left, Uri right)
    {
        return string.Equals(left.Scheme, right.Scheme, StringComparison.OrdinalIgnoreCase)
            && string.Equals(left.Host, right.Host, StringComparison.OrdinalIgnoreCase)
            && left.Port == right.Port;
    }

    public static string GetPathPrefix(Uri start)
    {
        string path = start.AbsolutePath;
        if (string.IsNullOrEmpty(path) || path == "/")
        {
            return "/";
        }

        if (path.EndsWith('/') || !Path.HasExtension(path))
        {
            return path.EndsWith('/') ? path : path + "/";
        }

        int slash = path.LastIndexOf('/');
        return slash <= 0 ? "/" : path[..(slash + 1)];
    }

    public static bool IsWithinPrefix(Uri start, Uri candidate)
    {
        if (!IsSameOrigin(start, candidate))
        {
            return false;
        }

        string prefix = GetPathPrefix(start);
        return candidate.AbsolutePath.StartsWith(prefix, StringComparison.Ordinal)
            || string.Equals(candidate.AbsolutePath.TrimEnd('/'), prefix.TrimEnd('/'), StringComparison.Ordinal);
    }
}
