// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Org.Models;

public sealed class OrgLink
{
    public required string Target { get; init; }

    public string? Description { get; init; }

    public string Raw { get; init; } = string.Empty;
}
