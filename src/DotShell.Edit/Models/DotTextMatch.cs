// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Edit.Models;

public sealed class DotTextMatch
{
    public required string Path { get; init; }

    public required int LineNumber { get; init; }

    public required int Column { get; init; }

    public required string LineText { get; init; }

    public required string MatchText { get; init; }
}
