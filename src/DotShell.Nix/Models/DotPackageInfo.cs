// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Nix.Models;

public sealed class DotPackageInfo
{
    public required string Name { get; init; }

    public string? Version { get; init; }

    public string? Kind { get; init; }

    public string? Source { get; init; }

    public string? NixStorePath { get; init; }

    public IReadOnlyList<string> RuntimeDeps { get; init; } = Array.Empty<string>();

    public IReadOnlyList<string> RequiredModules { get; init; } = Array.Empty<string>();

    public string? Description { get; init; }
}
