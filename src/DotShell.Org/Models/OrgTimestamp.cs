// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Org.Models;

public enum OrgRepeaterKind
{
    Cumulative,
    Restart,
    CatchUp,
}

public sealed class OrgRepeater
{
    public required OrgRepeaterKind Kind { get; init; }

    public required int Value { get; init; }

    public required char Unit { get; init; }

    public required string Raw { get; init; }
}

public sealed class OrgTimestamp
{
    public bool Active { get; init; }

    public DateTime Start { get; init; }

    public DateTime? End { get; init; }

    public bool HasTime { get; init; }

    public OrgRepeater? Repeater { get; init; }

    public string Raw { get; init; } = string.Empty;

    public DateTime Date => Start.Date;
}
