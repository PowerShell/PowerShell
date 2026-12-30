// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Edit.Models;

public sealed class DotFileMatch
{
    public required string Path { get; init; }

    public required string FullName { get; init; }

    public required string Name { get; init; }
}
