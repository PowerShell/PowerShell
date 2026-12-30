// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Nix.Models;

public sealed class DotPackageScaffoldResult
{
    public required string Name { get; init; }

    public required string Path { get; init; }

    public required DotPackageKind Kind { get; init; }

    public required string Version { get; init; }

    public required IReadOnlyList<string> Files { get; init; }
}
