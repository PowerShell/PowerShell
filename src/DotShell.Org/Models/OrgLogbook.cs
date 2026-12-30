// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Org.Models;

public sealed class OrgClockEntry
{
    public required OrgTimestamp Start { get; init; }

    public OrgTimestamp? End { get; init; }

    public TimeSpan? Duration { get; init; }

    public bool IsRunning => End is null;

    public string Raw { get; init; } = string.Empty;
}

public sealed class OrgLogbook
{
    public List<OrgClockEntry> Clocks { get; } = new();

    public List<string> Notes { get; } = new();
}
