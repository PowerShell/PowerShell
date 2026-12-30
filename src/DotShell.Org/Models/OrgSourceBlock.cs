// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Org.Models;

public sealed class OrgSourceBlock
{
    public string? Name { get; init; }

    public required string Language { get; init; }

    public string HeaderArguments { get; init; } = string.Empty;

    public Dictionary<string, string> Arguments { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    public required string Code { get; init; }

    public string? Results { get; set; }

    public int BeginLine { get; init; }

    public int EndLine { get; init; }

    public string? TanglePath =>
        Arguments.TryGetValue("tangle", out string? path) &&
        !string.Equals(path, "no", StringComparison.OrdinalIgnoreCase)
            ? path
            : null;
}
