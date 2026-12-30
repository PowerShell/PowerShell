// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Org.Models;

public sealed class OrgClockReportEntry
{
    public required string Group { get; init; }

    public required string Key { get; init; }

    public TimeSpan Duration { get; init; }

    public string DurationText =>
        $"{(int)Duration.TotalHours:00}:{Duration.Minutes:00}";

    public int Minutes => (int)Math.Round(Duration.TotalMinutes);
}
