// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Org.Abstractions;

public sealed class BabelExecutionRequest
{
    public required string Language { get; init; }

    public required string Code { get; init; }

    public IReadOnlyDictionary<string, string> Variables { get; init; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    public string? WorkingDirectory { get; init; }
}
