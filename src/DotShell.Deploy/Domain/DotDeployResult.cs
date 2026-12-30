// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Deploy.Domain;

public sealed class DotDeployResult
{
    public required DotFleetNode Node { get; init; }

    public required string Profile { get; init; }

    public required string Action { get; init; }

    public string? StorePath { get; init; }

    public string? PreviousPath { get; init; }

    public string? Token { get; init; }

    public bool Confirmed { get; init; }

    public bool RolledBack { get; init; }

    public bool MagicRollbackArmed { get; init; }

    public bool Canary { get; init; }

    public int ExitCode { get; init; }

    public string Output { get; init; } = string.Empty;

    public string Error { get; init; } = string.Empty;

    public bool Succeeded => ExitCode == 0 && !RolledBack;
}
