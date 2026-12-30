// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Nix.Models;

public sealed class DotPackageValidationResult
{
    public required string Path { get; init; }

    public bool IsValid => Errors.Count == 0;

    public string? ModuleName { get; init; }

    public string? Version { get; init; }

    public DotPackageKind? Kind { get; init; }

    public List<string> Errors { get; init; } = new();

    public List<string> Warnings { get; init; } = new();
}
