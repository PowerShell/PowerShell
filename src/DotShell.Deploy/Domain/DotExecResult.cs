// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Deploy.Domain;

public sealed class DotExecResult
{
    public required DotFleetNode Node { get; init; }

    public required int ExitCode { get; init; }

    public required string StdOut { get; init; }

    public required string StdErr { get; init; }

    public required TimeSpan Duration { get; init; }

    public bool Succeeded => ExitCode == 0;
}
