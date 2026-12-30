// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Edit.Abstractions;

public sealed class EditorProcessResult
{
    public required int ExitCode { get; init; }

    public required string StandardOutput { get; init; }

    public required string StandardError { get; init; }

    public bool Succeeded => ExitCode == 0;
}
