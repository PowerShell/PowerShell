// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Org.Models;

public sealed class OrgKeyword
{
    public required string Key { get; init; }

    public required string Value { get; init; }

    public int LineNumber { get; init; }
}
