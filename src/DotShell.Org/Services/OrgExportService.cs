// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using DotShell.Org.Abstractions;
using DotShell.Org.Models;
using DotShell.Org.Runtime;

namespace DotShell.Org.Services;

public sealed class OrgExportService
{
    private readonly OrgWorkspace _workspace;
    private readonly IOrgFileStore _files;
    private readonly IOrgClock _clock;

    public OrgExportService(OrgWorkspace workspace, IOrgFileStore files, IOrgClock clock)
    {
        _workspace = workspace;
        _files = files;
        _clock = clock;
    }

    public OrgExportResult Export(string? path, string format, string? outputPath, bool whatIf)
    {
        string normalized = (format ?? "Markdown").Trim();
        IReadOnlyList<OrgDocument> documents = _workspace.LoadMany(path);
        string content = normalized.ToLowerInvariant() switch
        {
            "html" => ToHtml(documents),
            "json" => ToJson(documents),
            "ics" or "ical" or "icalendar" => ToIcs(documents),
            _ => ToMarkdown(documents),
        };

        string? written = null;
        if (!string.IsNullOrWhiteSpace(outputPath) && !whatIf)
        {
            written = OrgPaths.Expand(outputPath);
            _files.WriteAllText(written, content);
        }

        return new OrgExportResult
        {
            Format = normalized,
            Path = written,
            Content = content,
        };
    }

    private static string ToMarkdown(IReadOnlyList<OrgDocument> documents)
    {
        var builder = new StringBuilder();
        foreach (OrgDocument document in documents)
        {
            if (!string.IsNullOrWhiteSpace(document.Title))
            {
                builder.Append("# ");
                builder.Append(document.Title);
                builder.Append("\n\n");
            }

            foreach (OrgNode node in document.Flatten())
            {
                builder.Append('#', Math.Min(6, node.Level + 1));
                builder.Append(' ');
                if (!string.IsNullOrEmpty(node.Todo))
                {
                    builder.Append(node.Todo);
                    builder.Append(' ');
                }

                builder.Append(node.Title);
                builder.Append('\n');
                if (node.Scheduled is not null)
                {
                    builder.Append("- Scheduled: ");
                    builder.Append(node.Scheduled.Raw);
                    builder.Append('\n');
                }

                if (node.Deadline is not null)
                {
                    builder.Append("- Deadline: ");
                    builder.Append(node.Deadline.Raw);
                    builder.Append('\n');
                }

                if (!string.IsNullOrWhiteSpace(node.Body))
                {
                    builder.Append('\n');
                    builder.Append(ConvertBodyToMarkdown(node));
                    builder.Append('\n');
                }

                builder.Append('\n');
            }
        }

        return builder.ToString();
    }

    private static string ConvertBodyToMarkdown(OrgNode node)
    {
        var builder = new StringBuilder();
        foreach (string line in node.BodyLines)
        {
            if (line.TrimStart().StartsWith("#+BEGIN_SRC", StringComparison.OrdinalIgnoreCase))
            {
                string lang = line.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1).FirstOrDefault() ?? string.Empty;
                builder.Append("```");
                builder.Append(lang);
                builder.Append('\n');
                continue;
            }

            if (line.TrimStart().StartsWith("#+END_SRC", StringComparison.OrdinalIgnoreCase))
            {
                builder.Append("```\n");
                continue;
            }

            builder.Append(ConvertLinks(line, markdown: true));
            builder.Append('\n');
        }

        return builder.ToString();
    }

    private static string ToHtml(IReadOnlyList<OrgDocument> documents)
    {
        var builder = new StringBuilder();
        builder.Append("<!DOCTYPE html>\n<html lang=\"en\">\n<head>\n<meta charset=\"utf-8\" />\n");
        builder.Append("<title>");
        string title = documents.Count > 0 ? documents[0].Title ?? "Org export" : "Org export";
        builder.Append(WebUtility.HtmlEncode(title));
        builder.Append("</title>\n<style>\n");
        builder.Append("body{font-family:Georgia,serif;max-width:52rem;margin:2rem auto;padding:0 1rem;line-height:1.5;color:#1b1b1b;background:#fafafa;}");
        builder.Append("h1,h2,h3{font-family:system-ui,sans-serif;} .todo{color:#9a3412;font-weight:700;} .done{color:#166534;}");
        builder.Append("table{border-collapse:collapse;} td,th{border:1px solid #d4d4d4;padding:.3rem .6rem;}");
        builder.Append("pre{background:#111827;color:#f9fafb;padding:1rem;overflow:auto;} a{color:#1d4ed8;}\n");
        builder.Append("</style>\n</head>\n<body>\n");

        foreach (OrgDocument document in documents)
        {
            if (!string.IsNullOrWhiteSpace(document.Title))
            {
                builder.Append("<h1>");
                builder.Append(WebUtility.HtmlEncode(document.Title));
                builder.Append("</h1>\n");
            }

            foreach (OrgNode node in document.Flatten())
            {
                int level = Math.Min(6, node.Level + 1);
                builder.Append("<h");
                builder.Append(level);
                builder.Append('>');
                if (!string.IsNullOrEmpty(node.Todo))
                {
                    builder.Append("<span class=\"");
                    builder.Append(node.IsDone ? "done" : "todo");
                    builder.Append("\">");
                    builder.Append(WebUtility.HtmlEncode(node.Todo));
                    builder.Append("</span> ");
                }

                builder.Append(WebUtility.HtmlEncode(node.Title));
                builder.Append("</h");
                builder.Append(level);
                builder.Append(">\n");

                if (node.Tables.Count > 0)
                {
                    foreach (OrgTable table in node.Tables)
                    {
                        builder.Append("<table>\n");
                        bool header = true;
                        foreach (string[] row in table.Rows)
                        {
                            builder.Append("<tr>");
                            foreach (string cell in row)
                            {
                                builder.Append(header ? "<th>" : "<td>");
                                builder.Append(WebUtility.HtmlEncode(cell));
                                builder.Append(header ? "</th>" : "</td>");
                            }

                            builder.Append("</tr>\n");
                            header = false;
                        }

                        builder.Append("</table>\n");
                    }
                }

                if (node.Lists.Count > 0)
                {
                    builder.Append("<ul>\n");
                    foreach (OrgListItem item in node.Lists)
                    {
                        builder.Append("<li>");
                        if (item.Checkbox != OrgCheckboxState.None)
                        {
                            builder.Append(item.Checkbox == OrgCheckboxState.Checked ? "[X] " : "[ ] ");
                        }

                        builder.Append(WebUtility.HtmlEncode(item.Text));
                        builder.Append("</li>\n");
                    }

                    builder.Append("</ul>\n");
                }

                foreach (OrgSourceBlock block in node.SourceBlocks)
                {
                    builder.Append("<pre><code class=\"language-");
                    builder.Append(WebUtility.HtmlEncode(block.Language));
                    builder.Append("\">");
                    builder.Append(WebUtility.HtmlEncode(block.Code));
                    builder.Append("</code></pre>\n");
                }
            }
        }

        builder.Append("</body>\n</html>\n");
        return builder.ToString();
    }

    private static string ToJson(IReadOnlyList<OrgDocument> documents)
    {
        var payload = documents.Select(document => new
        {
            document.Path,
            document.Title,
            document.Author,
            Keywords = document.Keywords.Select(k => new { k.Key, k.Value }),
            Headlines = document.Flatten().Select(node => new
            {
                node.LineNumber,
                node.Level,
                node.Todo,
                node.Priority,
                node.Title,
                node.Tags,
                node.InheritedTags,
                Scheduled = node.Scheduled?.Raw,
                Deadline = node.Deadline?.Raw,
                Closed = node.Closed?.Raw,
                node.Properties,
                node.Id,
                node.Body,
            }),
        });

        return JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true });
    }

    private string ToIcs(IReadOnlyList<OrgDocument> documents)
    {
        var builder = new StringBuilder();
        AppendIcs(builder, "BEGIN:VCALENDAR");
        AppendIcs(builder, "VERSION:2.0");
        AppendIcs(builder, "PRODID:-//Dot Shell//DotShell.Org//EN");
        AppendIcs(builder, "CALSCALE:GREGORIAN");
        string stamp = _clock.Now.ToUniversalTime().ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);

        foreach (OrgDocument document in documents)
        {
            foreach (OrgNode node in document.Flatten())
            {
                if (node.Scheduled is not null)
                {
                    WriteEvent(builder, node, node.Scheduled, "SCHEDULED", stamp);
                }

                if (node.Deadline is not null)
                {
                    WriteEvent(builder, node, node.Deadline, "DEADLINE", stamp);
                }

                if (!string.IsNullOrEmpty(node.Todo))
                {
                    WriteTodo(builder, node, stamp);
                }
            }
        }

        AppendIcs(builder, "END:VCALENDAR");
        return builder.ToString();
    }

    private static void WriteEvent(StringBuilder builder, OrgNode node, OrgTimestamp stamp, string kind, string dtstamp)
    {
        AppendIcs(builder, "BEGIN:VEVENT");
        AppendIcs(builder, "UID:" + Uid(node, kind));
        AppendIcs(builder, "DTSTAMP:" + dtstamp);
        AppendIcs(builder, FormatIcsDate("DTSTART", stamp));
        if (stamp.End is not null)
        {
            AppendIcs(builder, FormatIcsDate("DTEND", new OrgTimestamp { Start = stamp.End.Value, HasTime = stamp.HasTime, Active = stamp.Active }));
        }

        AppendIcs(builder, "SUMMARY:" + Escape(node.Title));
        AppendIcs(builder, "DESCRIPTION:" + Escape(kind + " " + stamp.Raw));
        AppendIcs(builder, "END:VEVENT");
    }

    private static void WriteTodo(StringBuilder builder, OrgNode node, string dtstamp)
    {
        AppendIcs(builder, "BEGIN:VTODO");
        AppendIcs(builder, "UID:" + Uid(node, "TODO"));
        AppendIcs(builder, "DTSTAMP:" + dtstamp);
        if (node.Deadline is not null)
        {
            AppendIcs(builder, FormatIcsDate("DUE", node.Deadline));
        }
        else if (node.Scheduled is not null)
        {
            AppendIcs(builder, FormatIcsDate("DTSTART", node.Scheduled));
        }

        AppendIcs(builder, "SUMMARY:" + Escape(node.Title));
        AppendIcs(builder, "STATUS:" + (node.IsDone ? "COMPLETED" : "NEEDS-ACTION"));
        if (!string.IsNullOrEmpty(node.Priority))
        {
            AppendIcs(builder, "PRIORITY:" + (node.Priority == "A" ? "1" : node.Priority == "C" ? "9" : "5"));
        }

        AppendIcs(builder, "END:VTODO");
    }

    private static string FormatIcsDate(string name, OrgTimestamp stamp)
    {
        if (stamp.HasTime)
        {
            return name + ":" + stamp.Start.ToString("yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture);
        }

        return name + ";VALUE=DATE:" + stamp.Start.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
    }

    private static string Uid(OrgNode node, string kind)
    {
        string id = node.Id ?? $"{Path.GetFileName(node.Path)}-{node.LineNumber}-{kind}";
        return Escape(id) + "@dotshell.org";
    }

    private static void AppendIcs(StringBuilder builder, string line)
    {
        builder.Append(line);
        builder.Append("\r\n");
    }

    private static string Escape(string value) =>
        value.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace(";", "\\;", StringComparison.Ordinal)
            .Replace(",", "\\,", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal);

    private static string ConvertLinks(string line, bool markdown)
    {
        return System.Text.RegularExpressions.Regex.Replace(
            line,
            @"\[\[(?<target>[^\]]+)\](?:\[(?<desc>[^\]]+)\])?\]",
            match =>
            {
                string target = match.Groups["target"].Value;
                string desc = match.Groups["desc"].Success ? match.Groups["desc"].Value : target;
                return markdown ? $"[{desc}]({target})" : desc;
            });
    }
}
