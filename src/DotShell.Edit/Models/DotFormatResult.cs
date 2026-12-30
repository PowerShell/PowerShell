// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Edit.Models;

public sealed class DotFormatResult
{
    public required string Path { get; init; }

    public string? Formatter { get; init; }

    public bool Changed { get; init; }

    public bool Success { get; init; }

    public string? Error { get; init; }
}
