// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using DotShell.Docs.Abstractions;
using DotShell.Docs.Models;

namespace DotShell.Docs.Infrastructure;

public sealed class TerminalDocHtmlRenderer : IDocHtmlRenderer
{
    private static readonly Regex TagRegex = new(@"</?([a-zA-Z0-9]+)([^>]*)>|<!--.*?-->", RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex AttrRegex = new(@"([a-zA-Z_:][-a-zA-Z0-9_:.]*)\s*=\s*(""([^""]*)""|'([^']*)'|([^\s""'>]+))", RegexOptions.Compiled);

    public string Render(string html, DocHtmlRenderOptions options)
    {
        if (options.Raw)
        {
            return html;
        }

        string source = html ?? string.Empty;
        if (!string.IsNullOrEmpty(options.Anchor))
        {
            source = SliceFromAnchor(source, options.Anchor) ?? source;
        }

        source = Regex.Replace(source, @"<script\b[^>]*>.*?</script>", string.Empty, RegexOptions.Singleline | RegexOptions.IgnoreCase);
        source = Regex.Replace(source, @"<style\b[^>]*>.*?</style>", string.Empty, RegexOptions.Singleline | RegexOptions.IgnoreCase);

        var output = new StringBuilder();
        var stack = new Stack<string>();
        int last = 0;
        bool inPre = false;
        int listDepth = 0;
        bool ordered = false;
        int orderedIndex = 0;
        var tableRows = new List<List<string>>();
        List<string>? currentRow = null;
        var cell = new StringBuilder();
        bool inCell = false;

        foreach (Match match in TagRegex.Matches(source))
        {
            AppendText(output, source[last..match.Index], inPre, inCell, cell);
            last = match.Index + match.Length;

            if (match.Value.StartsWith("<!--", StringComparison.Ordinal))
            {
                continue;
            }

            string tag = match.Groups[1].Value.ToLowerInvariant();
            bool closing = match.Value.StartsWith("</", StringComparison.Ordinal);
            Dictionary<string, string> attrs = ParseAttributes(match.Groups[2].Value);

            if (!closing)
            {
                stack.Push(tag);
                switch (tag)
                {
                    case "h1":
                    case "h2":
                    case "h3":
                    case "h4":
                    case "h5":
                    case "h6":
                        EnsureBlankLine(output);
                        break;
                    case "p":
                    case "div":
                    case "section":
                    case "article":
                    case "header":
                    case "footer":
                        EnsureNewline(output);
                        break;
                    case "br":
                        output.AppendLine();
                        break;
                    case "pre":
                        inPre = true;
                        EnsureNewline(output);
                        break;
                    case "ul":
                        listDepth++;
                        ordered = false;
                        EnsureNewline(output);
                        break;
                    case "ol":
                        listDepth++;
                        ordered = true;
                        orderedIndex = 0;
                        EnsureNewline(output);
                        break;
                    case "li":
                        EnsureNewline(output);
                        output.Append(' ', Math.Max(0, listDepth - 1) * 2);
                        if (ordered)
                        {
                            orderedIndex++;
                            output.Append(orderedIndex).Append('.').Append(' ');
                        }
                        else
                        {
                            output.Append('•').Append(' ');
                        }

                        break;
                    case "table":
                        tableRows.Clear();
                        EnsureNewline(output);
                        break;
                    case "tr":
                        currentRow = new List<string>();
                        break;
                    case "td":
                    case "th":
                        inCell = true;
                        cell.Clear();
                        break;
                    case "a":
                        break;
                    case "code":
                        if (!inPre && !options.Plain)
                        {
                            output.Append("\u001b[36m");
                        }

                        break;
                }
            }
            else
            {
                if (stack.Count > 0)
                {
                    stack.Pop();
                }

                switch (tag)
                {
                    case "h1":
                    case "h2":
                    case "h3":
                    case "h4":
                    case "h5":
                    case "h6":
                        string heading = LastLine(output).Trim();
                        if (!options.Plain && heading.Length > 0)
                        {
                            ReplaceLastLine(output, "\u001b[1m\u001b[33m" + heading.ToUpperInvariant() + "\u001b[0m");
                        }
                        else if (heading.Length > 0)
                        {
                            ReplaceLastLine(output, heading.ToUpperInvariant());
                        }

                        output.AppendLine();
                        output.AppendLine();
                        break;
                    case "p":
                    case "div":
                    case "li":
                        EnsureNewline(output);
                        break;
                    case "pre":
                        inPre = false;
                        EnsureNewline(output);
                        output.AppendLine();
                        break;
                    case "ul":
                    case "ol":
                        listDepth = Math.Max(0, listDepth - 1);
                        EnsureNewline(output);
                        break;
                    case "code":
                        if (!inPre && !options.Plain)
                        {
                            output.Append("\u001b[0m");
                        }

                        break;
                    case "a":
                        if (attrs.TryGetValue("href", out string? href) && !string.IsNullOrWhiteSpace(href))
                        {
                            output.Append(" (").Append(href).Append(')');
                        }

                        break;
                    case "td":
                    case "th":
                        inCell = false;
                        currentRow?.Add(CollapseWhitespace(cell.ToString()));
                        break;
                    case "tr":
                        if (currentRow is not null)
                        {
                            tableRows.Add(currentRow);
                            currentRow = null;
                        }

                        break;
                    case "table":
                        RenderTable(output, tableRows);
                        tableRows.Clear();
                        break;
                }
            }
        }

        AppendText(output, source[last..], inPre, inCell, cell);
        string text = CollapseBlankLines(WebUtility.HtmlDecode(output.ToString())).Trim() + Environment.NewLine;
        return options.Plain ? StripAnsi(text) : text;
    }

    internal static string? SliceFromAnchor(string html, string anchor)
    {
        string pattern = $@"(?is)<[^>]*(?:id|name)\s*=\s*[""']{Regex.Escape(anchor)}[""'][^>]*>";
        Match match = Regex.Match(html, pattern);
        return match.Success ? html[match.Index..] : null;
    }

    private static void AppendText(StringBuilder output, string text, bool inPre, bool inCell, StringBuilder cell)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        string decoded = WebUtility.HtmlDecode(text);
        if (!inPre)
        {
            decoded = Regex.Replace(decoded, @"[ \t]*\r?\n[ \t]*", " ");
        }

        if (inCell)
        {
            cell.Append(decoded);
        }
        else
        {
            output.Append(decoded);
        }
    }

    private static Dictionary<string, string> ParseAttributes(string raw)
    {
        var attrs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match match in AttrRegex.Matches(raw))
        {
            string value = match.Groups[3].Success ? match.Groups[3].Value
                : match.Groups[4].Success ? match.Groups[4].Value
                : match.Groups[5].Value;
            attrs[match.Groups[1].Value] = WebUtility.HtmlDecode(value);
        }

        return attrs;
    }

    private static void RenderTable(StringBuilder output, List<List<string>> rows)
    {
        if (rows.Count == 0)
        {
            return;
        }

        int columns = rows.Max(r => r.Count);
        var widths = new int[columns];
        foreach (List<string> row in rows)
        {
            for (int i = 0; i < row.Count; i++)
            {
                widths[i] = Math.Max(widths[i], row[i].Length);
            }
        }

        foreach (List<string> row in rows)
        {
            for (int i = 0; i < columns; i++)
            {
                string value = i < row.Count ? row[i] : string.Empty;
                output.Append(value.PadRight(widths[i] + 2));
            }

            output.AppendLine();
        }

        output.AppendLine();
    }

    private static void EnsureNewline(StringBuilder output)
    {
        if (output.Length == 0)
        {
            return;
        }

        if (output[^1] != '\n')
        {
            output.AppendLine();
        }
    }

    private static void EnsureBlankLine(StringBuilder output)
    {
        EnsureNewline(output);
        if (output.Length >= 2 && output[^2] != '\n')
        {
            output.AppendLine();
        }
    }

    private static string LastLine(StringBuilder output)
    {
        string text = output.ToString();
        int index = text.LastIndexOf('\n');
        return index < 0 ? text : text[(index + 1)..];
    }

    private static void ReplaceLastLine(StringBuilder output, string replacement)
    {
        string text = output.ToString();
        int index = text.LastIndexOf('\n');
        output.Clear();
        if (index >= 0)
        {
            output.Append(text[..(index + 1)]);
        }

        output.Append(replacement);
    }

    private static string CollapseWhitespace(string value)
    {
        return Regex.Replace(value, @"\s+", " ").Trim();
    }

    private static string CollapseBlankLines(string value)
    {
        return Regex.Replace(value, @"(\r?\n){3,}", Environment.NewLine + Environment.NewLine);
    }

    private static string StripAnsi(string value)
    {
        return Regex.Replace(value, @"\u001b\[[0-9;]*m", string.Empty);
    }
}
