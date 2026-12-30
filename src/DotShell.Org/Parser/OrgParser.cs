// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Text;
using System.Text.RegularExpressions;
using DotShell.Org.Models;

namespace DotShell.Org.Parser;

public sealed class OrgParser
{
    private static readonly Regex HeadlineRegex = new(@"^(\*+)\s+(.*)$", RegexOptions.Compiled);
    private static readonly Regex KeywordRegex = new(@"^#\+(?<key>[A-Za-z0-9_]+):\s*(?<value>.*)$", RegexOptions.Compiled);
    private static readonly Regex PriorityRegex = new(@"^\[#(?<p>[A-Za-z0-9])\]\s*", RegexOptions.Compiled);
    private static readonly Regex TagsRegex = new(@"\s+(?<tags>:[A-Za-z0-9_@#%:]+:)\s*$", RegexOptions.Compiled);
    private static readonly Regex PlanningRegex = new(
        @"(?<kind>SCHEDULED|DEADLINE|CLOSED):\s*(?<stamp>(?:<[^>]+>|\[[^\]]+\])(?:--(?:<[^>]+>|\[[^\]]+\]))?)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex DrawerStartRegex = new(@"^\s*:(?<name>[A-Za-z0-9_]+):\s*$", RegexOptions.Compiled);
    private static readonly Regex PropertyRegex = new(@"^\s*:(?<key>[^:]+):\s*(?<value>.*)$", RegexOptions.Compiled);
    private static readonly Regex ClockRegex = new(
        @"^\s*CLOCK:\s*(?<start>\[[^\]]+\])(?:--(?<end>\[[^\]]+\]))?(?:\s*=>\s*(?<dur>\d+:\d{2}))?\s*$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex ListRegex = new(
        @"^(?<indent>\s*)(?<bullet>[-+*]|\d+[.)])\s+(?:\[(?<box>[ X-])\]\s+)?(?<text>.*)$",
        RegexOptions.Compiled);
    private static readonly Regex CookieRegex = new(@"\[(?:(?<done>\d+)/(?<total>\d+)|(?<pct>\d+)%)\]", RegexOptions.Compiled);
    private static readonly Regex LinkRegex = new(@"\[\[(?<target>[^\]]+)\](?:\[(?<desc>[^\]]+)\])?\]", RegexOptions.Compiled);
    private static readonly Regex BeginSrcRegex = new(
        @"^\s*#\+BEGIN_SRC(?:\s+(?<lang>\S+))?(?:\s+(?<args>.*))?$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex HeaderArgRegex = new(@":(?<key>[\w-]+)\s+(?<value>.*?)(?=\s+:[\w-]+\s+|$)", RegexOptions.Compiled);
    private static readonly Regex TableSepRegex = new(@"^\s*\|[-+]+.*\|\s*$", RegexOptions.Compiled);

    public OrgDocument Parse(string text, string path = "")
    {
        string[] lines = SplitLines(text);
        var document = new OrgDocument { Path = path };
        document.TodoConfig = OrgTodoConfig.Parse(Environment.GetEnvironmentVariable("DOTSHELL_ORG_TODO_KEYWORDS"));

        int index = 0;
        while (index < lines.Length && !HeadlineRegex.IsMatch(lines[index]))
        {
            string line = lines[index];
            Match keyword = KeywordRegex.Match(line);
            if (keyword.Success)
            {
                string key = keyword.Groups["key"].Value;
                string value = keyword.Groups["value"].Value.Trim();
                document.Keywords.Add(new OrgKeyword { Key = key, Value = value, LineNumber = index + 1 });
                if (string.Equals(key, "TODO", StringComparison.OrdinalIgnoreCase))
                {
                    document.TodoConfig = OrgTodoConfig.Parse(value);
                }
                else if (string.Equals(key, "FILETAGS", StringComparison.OrdinalIgnoreCase))
                {
                    document.FileTags.AddRange(ParseTags(value));
                }
            }
            else
            {
                document.PreambleLines.Add(line);
            }

            index++;
        }

        var stack = new List<OrgNode>();
        while (index < lines.Length)
        {
            Match headline = HeadlineRegex.Match(lines[index]);
            if (!headline.Success)
            {
                index++;
                continue;
            }

            int start = index;
            int level = headline.Groups[1].Value.Length;
            index++;
            while (index < lines.Length)
            {
                Match next = HeadlineRegex.Match(lines[index]);
                if (next.Success)
                {
                    break;
                }

                index++;
            }

            OrgNode node = ParseHeadline(lines, start, index, path, document.TodoConfig);
            Attach(document, stack, node, level);
        }

        ApplyInheritance(document);
        ComputeCookies(document);
        ExtractPreambleStructures(document);
        return document;
    }

    public OrgDocument ParseFile(string path, string text) => Parse(text, path);

    private static OrgNode ParseHeadline(string[] lines, int start, int end, string path, OrgTodoConfig todos)
    {
        Match headline = HeadlineRegex.Match(lines[start]);
        string rest = headline.Groups[2].Value.Trim();
        string? todo = null;
        foreach (string keyword in todos.AllStates.OrderByDescending(k => k.Length))
        {
            if (rest.StartsWith(keyword + " ", StringComparison.Ordinal) ||
                string.Equals(rest, keyword, StringComparison.Ordinal))
            {
                todo = keyword;
                rest = rest.Length == keyword.Length ? string.Empty : rest[(keyword.Length + 1)..].TrimStart();
                break;
            }
        }

        string? priority = null;
        Match priorityMatch = PriorityRegex.Match(rest);
        if (priorityMatch.Success)
        {
            priority = priorityMatch.Groups["p"].Value.ToUpperInvariant();
            rest = rest[priorityMatch.Length..];
        }

        var tags = new List<string>();
        Match tagsMatch = TagsRegex.Match(rest);
        if (tagsMatch.Success)
        {
            tags.AddRange(ParseTags(tagsMatch.Groups["tags"].Value));
            rest = rest[..tagsMatch.Index].TrimEnd();
        }

        var node = new OrgNode
        {
            Path = path,
            LineNumber = start + 1,
            Level = headline.Groups[1].Value.Length,
            Todo = todo,
            Priority = priority,
            Title = rest.Trim(),
            Tags = tags,
            IsDone = todos.IsDone(todo),
        };

        Match cookie = CookieRegex.Match(node.Title);
        if (cookie.Success)
        {
            node.Cookie = cookie.Value;
        }

        int i = start + 1;
        if (i < end && PlanningRegex.IsMatch(lines[i]))
        {
            ParsePlanning(lines[i], node.Planning);
            node.PreambleLines.Add(lines[i]);
            i++;
        }

        while (i < end)
        {
            Match drawer = DrawerStartRegex.Match(lines[i]);
            if (!drawer.Success)
            {
                break;
            }

            string name = drawer.Groups["name"].Value;
            int drawerStart = i;
            i++;
            var drawerLines = new List<string>();
            while (i < end && !string.Equals(lines[i].Trim(), ":END:", StringComparison.OrdinalIgnoreCase))
            {
                drawerLines.Add(lines[i]);
                i++;
            }

            if (i < end)
            {
                i++;
            }

            if (string.Equals(name, "PROPERTIES", StringComparison.OrdinalIgnoreCase))
            {
                ParseProperties(drawerLines, node.Properties);
            }
            else if (string.Equals(name, "LOGBOOK", StringComparison.OrdinalIgnoreCase))
            {
                ParseLogbook(drawerLines, node.Logbook);
            }
            else
            {
                node.PreambleLines.Add(lines[drawerStart]);
                node.PreambleLines.AddRange(drawerLines);
                node.PreambleLines.Add(":END:");
            }
        }

        for (; i < end; i++)
        {
            node.BodyLines.Add(lines[i]);
        }

        node.Body = string.Join('\n', node.BodyLines).TrimEnd();
        ExtractBodyStructures(node);
        return node;
    }

    private static void ParsePlanning(string line, OrgPlanning planning)
    {
        foreach (Match match in PlanningRegex.Matches(line))
        {
            OrgTimestamp? stamp = OrgTimestampParser.Parse(match.Groups["stamp"].Value);
            switch (match.Groups["kind"].Value.ToUpperInvariant())
            {
                case "SCHEDULED":
                    planning.Scheduled = stamp;
                    break;
                case "DEADLINE":
                    planning.Deadline = stamp;
                    break;
                case "CLOSED":
                    planning.Closed = stamp;
                    break;
            }
        }
    }

    private static void ParseProperties(List<string> lines, Dictionary<string, string> properties)
    {
        foreach (string line in lines)
        {
            Match match = PropertyRegex.Match(line);
            if (match.Success)
            {
                properties[match.Groups["key"].Value.Trim()] = match.Groups["value"].Value.Trim();
            }
        }
    }

    private static void ParseLogbook(List<string> lines, OrgLogbook logbook)
    {
        foreach (string line in lines)
        {
            Match clock = ClockRegex.Match(line);
            if (clock.Success)
            {
                OrgTimestamp? start = OrgTimestampParser.Parse(clock.Groups["start"].Value);
                if (start is null)
                {
                    continue;
                }

                OrgTimestamp? end = clock.Groups["end"].Success
                    ? OrgTimestampParser.Parse(clock.Groups["end"].Value)
                    : null;
                TimeSpan? duration = clock.Groups["dur"].Success
                    ? OrgTimestampParser.ParseDuration(clock.Groups["dur"].Value)
                    : end is not null ? end.Start - start.Start : null;

                logbook.Clocks.Add(new OrgClockEntry
                {
                    Start = start,
                    End = end,
                    Duration = duration,
                    Raw = line.Trim(),
                });
            }
            else if (!string.IsNullOrWhiteSpace(line))
            {
                logbook.Notes.Add(line.Trim());
            }
        }
    }

    private static void ExtractPreambleStructures(OrgDocument document)
    {
        var preamble = new OrgNode
        {
            Path = document.Path,
            BodyLines = document.PreambleLines.ToList(),
        };
        ExtractBodyStructures(preamble);
        document.SourceBlocks.AddRange(preamble.SourceBlocks);
        document.Tables.AddRange(preamble.Tables);
    }

    private static void ExtractBodyStructures(OrgNode node)
    {
        string? pendingName = null;
        for (int i = 0; i < node.BodyLines.Count; i++)
        {
            string line = node.BodyLines[i];
            Match keyword = KeywordRegex.Match(line);
            if (keyword.Success && string.Equals(keyword.Groups["key"].Value, "NAME", StringComparison.OrdinalIgnoreCase))
            {
                pendingName = keyword.Groups["value"].Value.Trim();
                continue;
            }

            Match begin = BeginSrcRegex.Match(line);
            if (begin.Success)
            {
                string language = begin.Groups["lang"].Success ? begin.Groups["lang"].Value : "none";
                string args = begin.Groups["args"].Success ? begin.Groups["args"].Value.Trim() : string.Empty;
                int beginLine = i;
                i++;
                var code = new StringBuilder();
                while (i < node.BodyLines.Count &&
                       !node.BodyLines[i].TrimStart().StartsWith("#+END_SRC", StringComparison.OrdinalIgnoreCase))
                {
                    if (code.Length > 0)
                    {
                        code.Append('\n');
                    }

                    code.Append(node.BodyLines[i]);
                    i++;
                }

                string? results = null;
                int look = i + 1;
                if (look < node.BodyLines.Count &&
                    node.BodyLines[look].TrimStart().StartsWith("#+RESULTS:", StringComparison.OrdinalIgnoreCase))
                {
                    look++;
                    var resultText = new StringBuilder();
                    while (look < node.BodyLines.Count &&
                           (node.BodyLines[look].StartsWith(':') ||
                            node.BodyLines[look].TrimStart().StartsWith("#+BEGIN_", StringComparison.OrdinalIgnoreCase) ||
                            node.BodyLines[look].StartsWith('|') ||
                            string.IsNullOrWhiteSpace(node.BodyLines[look])))
                    {
                        if (string.IsNullOrWhiteSpace(node.BodyLines[look]) && resultText.Length > 0)
                        {
                            break;
                        }

                        if (resultText.Length > 0)
                        {
                            resultText.Append('\n');
                        }

                        resultText.Append(node.BodyLines[look]);
                        look++;
                    }

                    results = resultText.ToString().TrimEnd();
                }

                node.SourceBlocks.Add(new OrgSourceBlock
                {
                    Name = pendingName,
                    Language = language,
                    HeaderArguments = args,
                    Arguments = ParseHeaderArguments(args),
                    Code = code.ToString(),
                    Results = results,
                    BeginLine = beginLine,
                    EndLine = i,
                });
                pendingName = null;
                continue;
            }

            pendingName = null;

            if (IsTableLine(line))
            {
                var table = new OrgTable { LineNumber = node.LineNumber + i + 1 };
                int headerRows = 0;
                bool sawSeparator = false;
                while (i < node.BodyLines.Count && IsTableLine(node.BodyLines[i]))
                {
                    if (TableSepRegex.IsMatch(node.BodyLines[i]))
                    {
                        if (!sawSeparator)
                        {
                            headerRows = table.Rows.Count;
                            sawSeparator = true;
                        }
                    }
                    else
                    {
                        table.Rows.Add(SplitTableRow(node.BodyLines[i]));
                    }

                    i++;
                }

                table.HeaderRowCount = headerRows == 0 ? 1 : headerRows;
                node.Tables.Add(table);
                i--;
                continue;
            }

            Match list = ListRegex.Match(line);
            if (list.Success && !line.TrimStart().StartsWith('*'))
            {
                OrgCheckboxState checkbox = list.Groups["box"].Success
                    ? list.Groups["box"].Value switch
                    {
                        "X" or "x" => OrgCheckboxState.Checked,
                        "-" => OrgCheckboxState.Partial,
                        _ => OrgCheckboxState.Unchecked,
                    }
                    : OrgCheckboxState.None;

                string text = list.Groups["text"].Value;
                Match cookie = CookieRegex.Match(text);
                node.Lists.Add(new OrgListItem
                {
                    Indent = list.Groups["indent"].Value.Length,
                    Bullet = list.Groups["bullet"].Value,
                    Checkbox = checkbox,
                    Text = text,
                    Cookie = cookie.Success ? cookie.Value : null,
                    LineNumber = node.LineNumber + i + 1,
                });
            }
        }

        foreach (Match link in LinkRegex.Matches(node.Title + "\n" + node.Body))
        {
            node.Links.Add(new OrgLink
            {
                Target = link.Groups["target"].Value,
                Description = link.Groups["desc"].Success ? link.Groups["desc"].Value : null,
                Raw = link.Value,
            });
        }

        int done = node.Lists.Count(item => item.Checkbox == OrgCheckboxState.Checked);
        int total = node.Lists.Count(item => item.Checkbox != OrgCheckboxState.None);
        node.CheckboxDone = done;
        node.CheckboxTotal = total;
    }

    internal static Dictionary<string, string> ParseHeaderArguments(string args)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(args))
        {
            return result;
        }

        foreach (Match match in HeaderArgRegex.Matches(args))
        {
            result[match.Groups["key"].Value] = match.Groups["value"].Value.Trim();
        }

        return result;
    }

    private static void Attach(OrgDocument document, List<OrgNode> stack, OrgNode node, int level)
    {
        while (stack.Count > 0 && stack[^1].Level >= level)
        {
            stack.RemoveAt(stack.Count - 1);
        }

        if (stack.Count == 0)
        {
            document.Headlines.Add(node);
        }
        else
        {
            stack[^1].Children.Add(node);
        }

        stack.Add(node);
    }

    private static void ApplyInheritance(OrgDocument document)
    {
        foreach (OrgNode node in document.Headlines)
        {
            ApplyInheritance(node, document.FileTags);
        }
    }

    private static void ApplyInheritance(OrgNode node, IReadOnlyList<string> inherited)
    {
        var tags = new List<string>();
        foreach (string tag in inherited.Concat(node.Tags))
        {
            if (!tags.Contains(tag, StringComparer.OrdinalIgnoreCase))
            {
                tags.Add(tag);
            }
        }

        node.InheritedTags = tags;
        foreach (OrgNode child in node.Children)
        {
            ApplyInheritance(child, tags);
        }
    }

    private static void ComputeCookies(OrgDocument document)
    {
        foreach (OrgNode node in document.Flatten())
        {
            if (node.CheckboxTotal > 0 && node.Cookie is null)
            {
                node.Cookie = $"[{node.CheckboxDone}/{node.CheckboxTotal}]";
            }
        }
    }

    internal static List<string> ParseTags(string text)
    {
        return text.Split(':', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(tag => tag.Length > 0)
            .ToList();
    }

    private static bool IsTableLine(string line) =>
        line.TrimStart().StartsWith('|') && line.TrimEnd().EndsWith('|');

    private static string[] SplitTableRow(string line)
    {
        string trimmed = line.Trim();
        if (trimmed.StartsWith('|'))
        {
            trimmed = trimmed[1..];
        }

        if (trimmed.EndsWith('|'))
        {
            trimmed = trimmed[..^1];
        }

        return trimmed.Split('|').Select(cell => cell.Trim()).ToArray();
    }

    private static string[] SplitLines(string text)
    {
        return text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
    }
}
