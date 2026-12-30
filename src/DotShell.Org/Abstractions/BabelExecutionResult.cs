// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Org.Abstractions;

public sealed class BabelExecutionResult
{
    public int ExitCode { get; init; }

    public string StandardOutput { get; init; } = string.Empty;

    public string StandardError { get; init; } = string.Empty;

    public bool Succeeded => ExitCode == 0;
}
