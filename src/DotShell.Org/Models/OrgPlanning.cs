// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Org.Models;

public sealed class OrgPlanning
{
    public OrgTimestamp? Scheduled { get; set; }

    public OrgTimestamp? Deadline { get; set; }

    public OrgTimestamp? Closed { get; set; }

    public bool HasAny => Scheduled is not null || Deadline is not null || Closed is not null;
}
