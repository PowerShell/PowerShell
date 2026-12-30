// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Deploy.Domain;

public sealed class DotBuildResult
{
    public required DotFleetNode Node { get; init; }

    public required string Profile { get; init; }

    public string? StorePath { get; init; }

    public bool BuiltOnTarget { get; init; }

    public int ExitCode { get; init; }

    public string Output { get; init; } = string.Empty;

    public string Error { get; init; } = string.Empty;

    public bool Succeeded => ExitCode == 0 && !string.IsNullOrEmpty(StorePath);
}
