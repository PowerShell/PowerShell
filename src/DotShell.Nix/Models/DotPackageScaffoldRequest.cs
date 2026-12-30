// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Nix.Models;

public sealed class DotPackageScaffoldRequest
{
    public required string Name { get; init; }

    public required string Path { get; init; }

    public DotPackageKind Kind { get; init; } = DotPackageKind.Script;

    public string Version { get; init; } = "0.1.0";

    public string Author { get; init; } = "Dot Shell";

    public string License { get; init; } = "MIT";

    public string Description { get; init; } = "Dot Shell package";
}
