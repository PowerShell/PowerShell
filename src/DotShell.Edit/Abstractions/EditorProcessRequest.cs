// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Edit.Abstractions;

public sealed class EditorProcessRequest
{
    public required string FileName { get; init; }

    public required IReadOnlyList<string> Arguments { get; init; }

    public string? WorkingDirectory { get; init; }

    public IReadOnlyDictionary<string, string>? Environment { get; init; }

    /// <summary>
    /// When true, inherit the console so an interactive editor can run.
    /// </summary>
    public bool Interactive { get; init; }
}
