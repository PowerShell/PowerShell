// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Org.Abstractions;
using DotShell.Org.Models;

namespace DotShell.Org.Services;

public sealed class OrgAgendaQuery
{
    public int Days { get; init; } = 7;

    public bool Today { get; init; }

    public bool Overdue { get; init; }

    public bool TodoOnly { get; init; }

    public string? Tag { get; init; }

    public string? Priority { get; init; }
}

public sealed class OrgAgendaService
{
    private readonly OrgWorkspace _workspace;
    private readonly IOrgClock _clock;

    public OrgAgendaService(OrgWorkspace workspace, IOrgClock clock)
    {
        _workspace = workspace;
        _clock = clock;
    }

    public IReadOnlyList<OrgAgendaEntry> Build(string? path, OrgAgendaQuery query)
    {
        DateTime today = _clock.Now.Date;
        int days = query.Today ? 1 : Math.Max(1, query.Days);
        DateTime windowEnd = today.AddDays(days);
        var entries = new List<OrgAgendaEntry>();

        foreach (OrgDocument document in _workspace.LoadMany(path))
        {
            foreach (OrgNode node in document.Flatten())
            {
                if (node.IsDone)
                {
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(query.Tag) &&
                    !node.InheritedTags.Contains(query.Tag, StringComparer.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(query.Priority) &&
                    !string.Equals(node.Priority, query.Priority.TrimStart('#'), StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (query.TodoOnly && string.IsNullOrEmpty(node.Todo))
                {
                    continue;
                }

                AddDeadline(entries, node, today, windowEnd, query);
                AddScheduled(entries, node, today, windowEnd, query);
                AddUnscheduled(entries, node, query);
            }
        }

        return entries
            .OrderBy(entry => KindOrder(entry.Kind))
            .ThenBy(entry => entry.Date ?? DateTime.MaxValue)
            .ThenBy(entry => entry.Priority ?? "Z")
            .ThenBy(entry => entry.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static void AddDeadline(
        List<OrgAgendaEntry> entries,
        OrgNode node,
        DateTime today,
        DateTime windowEnd,
        OrgAgendaQuery query)
    {
        if (node.Deadline is null)
        {
            return;
        }

        DateTime date = node.Deadline.Date;
        if (date < today)
        {
            if (!query.Today)
            {
                entries.Add(Create(node, OrgAgendaKind.OverdueDeadline, date, "DEADLINE"));
            }

            return;
        }

        if (query.Overdue)
        {
            return;
        }

        if (date == today)
        {
            entries.Add(Create(node, OrgAgendaKind.Today, date, "DEADLINE"));
        }
        else if (!query.Today && date < windowEnd)
        {
            entries.Add(Create(node, OrgAgendaKind.Upcoming, date, "DEADLINE"));
        }
    }

    private static void AddScheduled(
        List<OrgAgendaEntry> entries,
        OrgNode node,
        DateTime today,
        DateTime windowEnd,
        OrgAgendaQuery query)
    {
        if (node.Scheduled is null || query.Overdue)
        {
            return;
        }

        DateTime date = node.Scheduled.Date;
        if (date < today)
        {
            if (!query.Today)
            {
                entries.Add(Create(node, OrgAgendaKind.OverdueDeadline, date, "SCHEDULED"));
            }

            return;
        }

        if (date == today)
        {
            entries.Add(Create(node, OrgAgendaKind.Today, date, "SCHEDULED"));
        }
        else if (!query.Today && date < windowEnd)
        {
            entries.Add(Create(node, OrgAgendaKind.Upcoming, date, "SCHEDULED"));
        }
    }

    private static void AddUnscheduled(List<OrgAgendaEntry> entries, OrgNode node, OrgAgendaQuery query)
    {
        if (query.Overdue || query.Today)
        {
            return;
        }

        if (string.IsNullOrEmpty(node.Todo) || node.Scheduled is not null || node.Deadline is not null)
        {
            return;
        }

        entries.Add(Create(node, OrgAgendaKind.UnscheduledTodo, null, null));
    }

    private static OrgAgendaEntry Create(OrgNode node, OrgAgendaKind kind, DateTime? date, string? planning) =>
        new()
        {
            Kind = kind,
            Path = node.Path,
            LineNumber = node.LineNumber,
            Todo = node.Todo,
            Priority = node.Priority,
            Title = node.Title,
            Tags = node.InheritedTags,
            Date = date,
            PlanningType = planning,
            Node = node,
        };

    private static int KindOrder(OrgAgendaKind kind) => kind switch
    {
        OrgAgendaKind.OverdueDeadline => 0,
        OrgAgendaKind.Today => 1,
        OrgAgendaKind.Upcoming => 2,
        _ => 3,
    };
}
