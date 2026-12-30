// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Nix.Abstractions;

public sealed class NixCommandRequest
{
    public required string FileName { get; init; }

    public required IReadOnlyList<string> Arguments { get; init; }

    public string? WorkingDirectory { get; init; }

    public IReadOnlyDictionary<string, string>? Environment { get; init; }
}
