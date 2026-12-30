// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Net;
using System.Text.RegularExpressions;
using DotShell.Docs.Abstractions;
using DotShell.Docs.Models;

namespace DotShell.Docs.Infrastructure;

public sealed class HtmlSymbolExtractor : IHtmlSymbolExtractor
{
    private static readonly Regex TitleRegex = new(@"<title[^>]*>(.*?)</title>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex HeadingRegex = new(@"<h([1-3])([^>]*)>(.*?)</h\1>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex DtRegex = new(@"<dt([^>]*)>(.*?)</dt>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex IdRegex = new(@"\b(?:id|name)\s*=\s*[""']([^""']+)[""']", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex NestedAnchorRegex = new(@"<a\b[^>]*(?:id|name)\s*=\s*[""']([^""']+)[""'][^>]*>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex TagStrip = new(@"<[^>]+>", RegexOptions.Compiled);
    private static readonly Regex FunctionLike = new(@"^[A-Za-z_][\w:.]*\s*\(.*\)$", RegexOptions.Compiled);
    private static readonly Regex CommandLike = new(@"^(?:[a-z0-9._-]+(?:\s+[a-z0-9._-]+)*)$", RegexOptions.Compiled);

    public IReadOnlyList<HtmlSymbol> Extract(string html, string relativePath)
    {
        var symbols = new List<HtmlSymbol>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Add(string name, string type, string path)
        {
            name = Clean(name);
            if (string.IsNullOrWhiteSpace(name))
            {
                return;
            }

            string key = type + "|" + name + "|" + path;
            if (seen.Add(key))
            {
                symbols.Add(new HtmlSymbol { Name = name, Type = type, Path = path });
            }
        }

        Match title = TitleRegex.Match(html);
        if (title.Success)
        {
            Add(title.Groups[1].Value, "Guide", relativePath);
        }

        foreach (Match heading in HeadingRegex.Matches(html))
        {
            int level = int.Parse(heading.Groups[1].Value);
            string inner = heading.Groups[3].Value;
            string name = Clean(inner);
            string? id = FirstId(heading.Groups[2].Value) ?? NestedAnchor(inner);
            string path = string.IsNullOrEmpty(id) ? relativePath : relativePath + "#" + id;
            string type = level == 1 ? "Guide" : "Section";
            if (LooksLikeFunction(name))
            {
                type = "Function";
            }
            else if (LooksLikeClass(name))
            {
                type = "Class";
            }
            else if (LooksLikeCommand(name) && level > 1)
            {
                type = "Command";
            }

            Add(name, type, path);
        }

        foreach (Match dt in DtRegex.Matches(html))
        {
            string inner = dt.Groups[2].Value;
            string name = Clean(inner);
            string? id = FirstId(dt.Groups[1].Value) ?? NestedAnchor(inner);
            string path = string.IsNullOrEmpty(id) ? relativePath : relativePath + "#" + id;
            string type = "Entry";
            if (LooksLikeFunction(name) || inner.Contains("<code", StringComparison.OrdinalIgnoreCase) && name.Contains('('))
            {
                type = "Function";
            }
            else if (LooksLikeClass(name))
            {
                type = "Class";
            }
            else if (LooksLikeCommand(name))
            {
                type = "Command";
            }

            Add(name, type, path);
        }

        return symbols;
    }

    private static string? FirstId(string attrs)
    {
        Match match = IdRegex.Match(attrs);
        return match.Success ? match.Groups[1].Value : null;
    }

    private static string? NestedAnchor(string inner)
    {
        Match match = NestedAnchorRegex.Match(inner);
        return match.Success ? match.Groups[1].Value : null;
    }

    private static string Clean(string value)
    {
        string text = TagStrip.Replace(value, string.Empty);
        return WebUtility.HtmlDecode(text).Replace('\n', ' ').Trim();
    }

    private static bool LooksLikeFunction(string name)
    {
        return FunctionLike.IsMatch(name) || (name.Contains('(') && name.Contains(')'));
    }

    private static bool LooksLikeClass(string name)
    {
        return name.StartsWith("class ", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("struct ", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("interface ", StringComparison.OrdinalIgnoreCase);
    }

    private static bool LooksLikeCommand(string name)
    {
        return name.Contains('-') && CommandLike.IsMatch(name.Replace(".", string.Empty));
    }
}
