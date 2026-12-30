// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Deploy.Domain;

public sealed class DotFleetNode
{
    public required string Name { get; init; }

    public required string Hostname { get; init; }

    public IReadOnlyList<string> Tags { get; init; } = Array.Empty<string>();

    public string SshUser { get; init; } = "root";

    public int SshPort { get; init; } = 22;

    public IReadOnlyList<string> SshOpts { get; init; } = Array.Empty<string>();

    public bool BuildOnTarget { get; init; }

    public IReadOnlyList<string> Substituters { get; init; } = Array.Empty<string>();

    public bool MagicRollback { get; init; } = true;

    public bool AutoRollback { get; init; } = true;

    public int ConfirmTimeout { get; init; } = 30;

    public int ActivationTimeout { get; init; } = 240;

    public bool AllowLocalDeployment { get; init; }

    public IReadOnlyDictionary<string, DotFleetProfile> Profiles { get; init; } =
        new Dictionary<string, DotFleetProfile>(StringComparer.Ordinal);

    public IReadOnlyDictionary<string, DotFleetKey> Keys { get; init; } =
        new Dictionary<string, DotFleetKey>(StringComparer.Ordinal);

    public DotFleetInstall? Install { get; init; }

    public string Flake { get; init; } = ".";
}
