// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Deploy.Domain;

public sealed class DotKeyUploadResult
{
    public required DotFleetNode Node { get; init; }

    public required string KeyName { get; init; }

    public required string DestinationPath { get; init; }

    public required string Sha256 { get; init; }

    public bool Uploaded { get; init; }

    public bool SkippedUnchanged { get; init; }

    public IReadOnlyList<string> RestartedUnits { get; init; } = Array.Empty<string>();

    public int ExitCode { get; init; }

    public string Error { get; init; } = string.Empty;

    public bool Succeeded => ExitCode == 0;
}
