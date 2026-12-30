// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Deploy.Domain;

public sealed class DotFleetKey
{
    public required string Name { get; init; }

    public required string Source { get; init; }

    public string DestDir { get; init; } = "/run/keys";

    public string User { get; init; } = "root";

    public string Group { get; init; } = "root";

    public string Permissions { get; init; } = "0400";

    public string UploadAt { get; init; } = "pre-activation";

    public IReadOnlyList<string> RestartUnits { get; init; } = Array.Empty<string>();

    public string? KeyFile { get; init; }

    public string? KeyCommand { get; init; }

    public bool HasText { get; init; }

    public string DestinationPath => DestDir.TrimEnd('/') + "/" + Name;
}
