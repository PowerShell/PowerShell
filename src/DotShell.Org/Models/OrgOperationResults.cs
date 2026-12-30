// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Org.Models;

public sealed class OrgCaptureResult
{
    public required string Path { get; init; }

    public required string Template { get; init; }

    public required string Title { get; init; }

    public string Text { get; init; } = string.Empty;
}

public sealed class OrgTodoChangeResult
{
    public required string Path { get; init; }

    public int LineNumber { get; init; }

    public required string Title { get; init; }

    public string? PreviousState { get; init; }

    public string? NewState { get; init; }

    public bool Repeated { get; init; }

    public DateTime? NextScheduled { get; init; }

    public DateTime? NextDeadline { get; init; }
}

public sealed class OrgBabelResult
{
    public required string Path { get; init; }

    public string? Name { get; init; }

    public required string Language { get; init; }

    public int ExitCode { get; init; }

    public string Output { get; init; } = string.Empty;

    public bool UpdatedResults { get; init; }
}

public sealed class OrgTangleResult
{
    public required string SourcePath { get; init; }

    public required string TargetPath { get; init; }

    public string? BlockName { get; init; }

    public int BytesWritten { get; init; }
}

public sealed class OrgExportResult
{
    public required string Format { get; init; }

    public string? Path { get; init; }

    public required string Content { get; init; }
}

public sealed class OrgClockResult
{
    public required string Path { get; init; }

    public required string Title { get; init; }

    public int LineNumber { get; init; }

    public DateTime Start { get; init; }

    public DateTime? End { get; init; }

    public string? Duration { get; init; }
}
