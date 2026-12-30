// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Org.Abstractions;
using DotShell.Org.Models;
using DotShell.Org.Parser;

namespace DotShell.Org.Services;

public sealed class OrgClockService
{
    private readonly OrgWorkspace _workspace;
    private readonly IOrgClock _clock;

    public OrgClockService(OrgWorkspace workspace, IOrgClock clock)
    {
        _workspace = workspace;
        _clock = clock;
    }

    public OrgClockResult Start(string path, int? line, string? title, string? id, bool whatIf)
    {
        OrgDocument document = _workspace.Load(path);
        OrgNode node = _workspace.FindHeadline(document, line, title, id);
        if (node.Logbook.Clocks.Any(clock => clock.IsRunning))
        {
            throw new InvalidOperationException($"Headline '{node.Title}' already has a running clock.");
        }

        DateTime now = _clock.Now;
        string raw = OrgTimestampParser.Format(now, active: false, includeTime: true);
        node.Logbook.Clocks.Add(new OrgClockEntry
        {
            Start = OrgTimestampParser.Parse(raw)!,
            Raw = "CLOCK: " + raw,
        });

        if (!whatIf)
        {
            _workspace.Save(document);
        }

        return new OrgClockResult
        {
            Path = document.Path,
            Title = node.Title,
            LineNumber = node.LineNumber,
            Start = now,
        };
    }

    public OrgClockResult Stop(string path, int? line, string? title, string? id, bool whatIf)
    {
        OrgDocument document = _workspace.Load(path);
        OrgNode node = FindClockTarget(document, line, title, id);
        OrgClockEntry? running = node.Logbook.Clocks.LastOrDefault(clock => clock.IsRunning);
        if (running is null)
        {
            throw new InvalidOperationException($"Headline '{node.Title}' has no running clock.");
        }

        DateTime now = _clock.Now;
        TimeSpan duration = now - running.Start.Start;
        if (duration < TimeSpan.Zero)
        {
            duration = TimeSpan.Zero;
        }

        string endRaw = OrgTimestampParser.Format(now, active: false, includeTime: true);
        int index = node.Logbook.Clocks.IndexOf(running);
        node.Logbook.Clocks[index] = new OrgClockEntry
        {
            Start = running.Start,
            End = OrgTimestampParser.Parse(endRaw),
            Duration = duration,
            Raw = $"CLOCK: {running.Start.Raw}--{endRaw} =>  {OrgTimestampParser.FormatDuration(duration)}",
        };

        if (!whatIf)
        {
            _workspace.Save(document);
        }

        return new OrgClockResult
        {
            Path = document.Path,
            Title = node.Title,
            LineNumber = node.LineNumber,
            Start = running.Start.Start,
            End = now,
            Duration = OrgTimestampParser.FormatDuration(duration),
        };
    }

    public IReadOnlyList<OrgClockReportEntry> Report(
        string? path,
        string groupBy,
        DateTime? since,
        DateTime? until)
    {
        DateTime now = _clock.Now;
        var totals = new Dictionary<string, TimeSpan>(StringComparer.OrdinalIgnoreCase);
        string group = string.IsNullOrWhiteSpace(groupBy) ? "file" : groupBy.Trim().ToLowerInvariant();

        foreach (OrgDocument document in _workspace.LoadMany(path))
        {
            foreach (OrgNode node in document.Flatten())
            {
                foreach (OrgClockEntry clock in node.Logbook.Clocks)
                {
                    DateTime start = clock.Start.Start;
                    DateTime end = clock.End?.Start ?? now;
                    if (since is not null && end < since)
                    {
                        continue;
                    }

                    if (until is not null && start > until)
                    {
                        continue;
                    }

                    TimeSpan duration = clock.Duration ?? (end - start);
                    foreach (string key in Keys(group, document, node))
                    {
                        totals[key] = totals.TryGetValue(key, out TimeSpan current) ? current + duration : duration;
                    }
                }
            }
        }

        return totals
            .OrderByDescending(pair => pair.Value)
            .ThenBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
            .Select(pair => new OrgClockReportEntry
            {
                Group = group,
                Key = pair.Key,
                Duration = pair.Value,
            })
            .ToList();
    }

    private OrgNode FindClockTarget(OrgDocument document, int? line, string? title, string? id)
    {
        if (line is > 0 || !string.IsNullOrWhiteSpace(title) || !string.IsNullOrWhiteSpace(id))
        {
            return _workspace.FindHeadline(document, line, title, id);
        }

        foreach (OrgNode node in document.Flatten())
        {
            if (node.Logbook.Clocks.Any(clock => clock.IsRunning))
            {
                return node;
            }
        }

        throw new InvalidOperationException("No running clock was found.");
    }

    private static IEnumerable<string> Keys(string group, OrgDocument document, OrgNode node)
    {
        return group switch
        {
            "headline" or "title" => new[] { node.Title },
            "tag" => node.InheritedTags.Count == 0 ? new[] { "(untagged)" } : node.InheritedTags,
            _ => new[] { document.Path },
        };
    }
}
