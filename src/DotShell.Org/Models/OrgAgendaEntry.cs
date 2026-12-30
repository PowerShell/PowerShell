// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Org.Models;

public enum OrgAgendaKind
{
    OverdueDeadline,
    Today,
    Upcoming,
    UnscheduledTodo,
}

public sealed class OrgAgendaEntry
{
    public required OrgAgendaKind Kind { get; init; }

    public required string Path { get; init; }

    public int LineNumber { get; init; }

    public string? Todo { get; init; }

    public string? Priority { get; init; }

    public required string Title { get; init; }

    public IReadOnlyList<string> Tags { get; init; } = Array.Empty<string>();

    public DateTime? Date { get; init; }

    public string? PlanningType { get; init; }

    public OrgNode? Node { get; init; }
}
