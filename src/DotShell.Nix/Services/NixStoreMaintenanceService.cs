// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Nix.Abstractions;
using DotShell.Nix.Runtime;

namespace DotShell.Nix.Services;

public sealed class NixMaintenanceResult
{
    public required string Command { get; init; }
    public required int ExitCode { get; init; }
    public required string Output { get; init; }
    public bool Succeeded => ExitCode == 0;
}

public sealed class NixStoreMaintenanceService
{
    private readonly NixCli _cli;

    public NixStoreMaintenanceService(NixCli cli)
    {
        _cli = cli;
    }

    public NixMaintenanceResult CollectGarbage(int? keepGenerations = null, string? olderThan = null, bool deleteOldSystemGenerations = false)
    {
        var arguments = new List<string>();
        if (deleteOldSystemGenerations)
        {
            arguments.Add("-d");
        }

        if (!string.IsNullOrWhiteSpace(olderThan))
        {
            arguments.Add("--delete-older-than");
            arguments.Add(olderThan);
        }

        NixCommandResult result = _cli.Run("nix-collect-garbage", arguments);
        return new NixMaintenanceResult
        {
            Command = "nix-collect-garbage " + string.Join(' ', arguments),
            ExitCode = result.ExitCode,
            Output = string.IsNullOrWhiteSpace(result.StandardOutput) ? result.StandardError : result.StandardOutput,
        };
    }

    public NixMaintenanceResult Optimise()
    {
        NixCommandResult result = _cli.RunNix("store", "optimise");
        return new NixMaintenanceResult
        {
            Command = "nix store optimise",
            ExitCode = result.ExitCode,
            Output = string.IsNullOrWhiteSpace(result.StandardOutput) ? result.StandardError : result.StandardOutput,
        };
    }
}
