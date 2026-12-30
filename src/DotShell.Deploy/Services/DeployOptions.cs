// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Deploy.Services;

public sealed class DeployOptions
{
    public IReadOnlyList<string>? Profiles { get; init; }

    public string Action { get; init; } = "switch";

    public bool Canary { get; init; }

    public int CanaryCount { get; init; } = 1;

    public bool? MagicRollback { get; init; }

    public bool? AutoRollback { get; init; }

    public int? ConfirmTimeout { get; init; }

    public int? ActivationTimeout { get; init; }

    public int Parallel { get; init; } = 4;

    public Func<Domain.DotFleetNode, bool>? HealthCheck { get; init; }

    public bool WhatIf { get; init; }
}
