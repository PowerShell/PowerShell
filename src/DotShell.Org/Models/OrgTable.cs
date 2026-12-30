// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Org.Models;

public sealed class OrgTable
{
    public List<string[]> Rows { get; } = new();

    public int HeaderRowCount { get; set; } = 1;

    public int LineNumber { get; init; }

    public IReadOnlyList<string> Headers =>
        Rows.Count == 0 ? Array.Empty<string>() : Rows[0];

    public IEnumerable<string[]> DataRows =>
        Rows.Skip(Math.Min(HeaderRowCount, Rows.Count));
}
