// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Deploy.Domain;

public sealed class DotFleetInstall
{
    public string? DiskoConfig { get; init; }

    public string DiskoMode { get; init; } = "format,mount";

    public string? KexecUrl { get; init; }

    public string? ExtraFiles { get; init; }

    public string? HardwareConfigPath { get; init; }
}
