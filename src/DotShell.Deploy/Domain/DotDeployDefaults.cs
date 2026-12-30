// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Deploy.Domain;

public sealed class DotDeployDefaults
{
    public string SshUser { get; init; } = "root";

    public IReadOnlyList<string> SshOpts { get; init; } = Array.Empty<string>();

    public bool BuildOnTarget { get; init; }

    public bool MagicRollback { get; init; } = true;

    public bool AutoRollback { get; init; } = true;

    public int ConfirmTimeout { get; init; } = 30;

    public int ActivationTimeout { get; init; } = 240;

    public bool AllowLocalDeployment { get; init; }
}
