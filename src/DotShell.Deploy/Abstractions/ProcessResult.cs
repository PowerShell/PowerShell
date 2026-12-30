// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Deploy.Abstractions;

public sealed class ProcessResult
{
    public required int ExitCode { get; init; }

    public required string StandardOutput { get; init; }

    public required string StandardError { get; init; }

    public bool TimedOut { get; init; }

    public TimeSpan Duration { get; init; }

    public bool Succeeded => ExitCode == 0 && !TimedOut;
}
