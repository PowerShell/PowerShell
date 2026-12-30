// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Nix.Abstractions;
using DotShell.Nix.Runtime;

namespace DotShell.Nix.Services;

public sealed class NixOsRebuildResult
{
    public required string Action { get; init; }
    public required int ExitCode { get; init; }
    public required string Output { get; init; }
    public required string Error { get; init; }
    public bool Succeeded => ExitCode == 0;
}

public sealed class NixOsRebuildService
{
    private static readonly HashSet<string> AllowedActions = new(StringComparer.OrdinalIgnoreCase)
    {
        "switch", "boot", "test", "build", "dry-build",
    };

    private readonly NixCli _cli;

    public NixOsRebuildService(NixCli cli)
    {
        _cli = cli;
    }

    public NixOsRebuildResult Rebuild(
        string action,
        string? flake = null,
        string? targetHost = null,
        string? buildHost = null)
    {
        if (!AllowedActions.Contains(action))
        {
            throw new ArgumentOutOfRangeException(nameof(action), action, "Action must be switch, boot, test, build, or dry-build.");
        }

        var arguments = new List<string> { action };
        if (!string.IsNullOrWhiteSpace(flake))
        {
            arguments.Add("--flake");
            arguments.Add(flake);
        }

        if (!string.IsNullOrWhiteSpace(targetHost))
        {
            arguments.Add("--target-host");
            arguments.Add(targetHost);
        }

        if (!string.IsNullOrWhiteSpace(buildHost))
        {
            arguments.Add("--build-host");
            arguments.Add(buildHost);
        }

        NixCommandResult result = _cli.Run("nixos-rebuild", arguments);
        return new NixOsRebuildResult
        {
            Action = action,
            ExitCode = result.ExitCode,
            Output = result.StandardOutput,
            Error = result.StandardError,
        };
    }
}
