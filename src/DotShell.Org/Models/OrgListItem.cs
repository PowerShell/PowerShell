// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Org.Models;

public enum OrgCheckboxState
{
    None,
    Unchecked,
    Checked,
    Partial,
}

public sealed class OrgListItem
{
    public int Indent { get; init; }

    public string Bullet { get; init; } = "-";

    public OrgCheckboxState Checkbox { get; init; }

    public string Text { get; init; } = string.Empty;

    public string? Cookie { get; init; }

    public int LineNumber { get; init; }
}
