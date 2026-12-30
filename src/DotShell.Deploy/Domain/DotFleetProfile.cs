// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Deploy.Domain;

public sealed class DotFleetProfile
{
    public required string Name { get; init; }

    public string Type { get; init; } = "nixos";

    public required string ProfilePath { get; init; }

    public string User { get; init; } = "root";

    public required string Path { get; init; }

    public string? ActivateScript { get; init; }

    public bool MagicRollback { get; init; } = true;

    public bool AutoRollback { get; init; } = true;

    public int ConfirmTimeout { get; init; } = 30;

    public int ActivationTimeout { get; init; } = 240;
}
