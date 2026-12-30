// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Deploy.Abstractions;
using DotShell.Deploy.Domain;
using DotShell.Deploy.Runtime;

namespace DotShell.Deploy.Services;

public sealed class DeployService
{
    private readonly NixCli _nix;
    private readonly SshCli _ssh;
    private readonly FleetBuildService _build;
    private readonly KeyUploadService _keys;

    public DeployService(NixCli nix, SshCli ssh, FleetBuildService build, KeyUploadService keys)
    {
        _nix = nix;
        _ssh = ssh;
        _build = build;
        _keys = keys;
    }

    public IReadOnlyList<DotDeployResult> Deploy(
        IReadOnlyList<DotFleetNode> nodes,
        IReadOnlyList<DotBuildResult>? buildResults,
        DeployOptions options)
    {
        if (!DeployAction.Allowed.Contains(options.Action))
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.Action, "Action must be switch, boot, test, or dry-activate.");
        }

        var results = new List<DotDeployResult>();
        IReadOnlyList<DotFleetNode> ordered = nodes;
        int canaryCount = options.Canary ? Math.Max(1, options.CanaryCount) : 0;

        if (options.Canary)
        {
            foreach (DotFleetNode node in ordered.Take(canaryCount))
            {
                IReadOnlyList<DotDeployResult> canaryResults = DeployNode(node, buildResults, options, canary: true);
                results.AddRange(canaryResults);
                bool failed = canaryResults.Any(result => !result.Succeeded);
                bool healthy = options.HealthCheck is null || options.HealthCheck(node);
                if (failed || !healthy)
                {
                    foreach (DotFleetNode skipped in ordered.Skip(canaryCount))
                    {
                        results.Add(new DotDeployResult
                        {
                            Node = skipped,
                            Profile = options.Profiles is { Count: > 0 } profiles ? profiles[0] : "system",
                            Action = options.Action,
                            Canary = false,
                            ExitCode = 1,
                            Error = $"Aborted because canary node '{node.Name}' failed.",
                            RolledBack = canaryResults.Any(result => result.RolledBack),
                        });
                    }

                    return results;
                }
            }

            ordered = ordered.Skip(canaryCount).ToList();
        }

        if (options.Parallel <= 1)
        {
            foreach (DotFleetNode node in ordered)
            {
                results.AddRange(DeployNode(node, buildResults, options, canary: false));
            }
        }
        else
        {
            var bag = new System.Collections.Concurrent.ConcurrentBag<DotDeployResult>();
            Parallel.ForEach(ordered, new ParallelOptions { MaxDegreeOfParallelism = options.Parallel }, node =>
            {
                foreach (DotDeployResult result in DeployNode(node, buildResults, options, canary: false))
                {
                    bag.Add(result);
                }
            });
            results.AddRange(bag);
        }

        return results;
    }

    private IReadOnlyList<DotDeployResult> DeployNode(
        DotFleetNode node,
        IReadOnlyList<DotBuildResult>? buildResults,
        DeployOptions options,
        bool canary)
    {
        LocalDeploymentGuard.EnsureAllowed(node);
        var results = new List<DotDeployResult>();
        foreach (DotFleetProfile profile in FleetBuildService.SelectProfiles(node, options.Profiles))
        {
            results.Add(DeployProfile(node, profile, buildResults, options, canary));
        }

        return results;
    }

    private DotDeployResult DeployProfile(
        DotFleetNode node,
        DotFleetProfile profile,
        IReadOnlyList<DotBuildResult>? buildResults,
        DeployOptions options,
        bool canary)
    {
        bool magic = options.MagicRollback ?? profile.MagicRollback;
        bool auto = options.AutoRollback ?? profile.AutoRollback;
        int confirmTimeout = options.ConfirmTimeout ?? profile.ConfirmTimeout;
        int activationTimeout = options.ActivationTimeout ?? profile.ActivationTimeout;

        if (options.WhatIf)
        {
            return new DotDeployResult
            {
                Node = node,
                Profile = profile.Name,
                Action = options.Action,
                StorePath = profile.Path,
                Canary = canary,
                ExitCode = 0,
                Output = $"WhatIf: deploy {profile.Name} to {node.Hostname}",
            };
        }

        string storePath = ResolveStorePath(node, profile, buildResults);
        if (!node.BuildOnTarget)
        {
            string destination = $"ssh-ng://{node.SshUser}@{node.Hostname}";
            ProcessResult copy = _nix.RunNix(new[] { "copy", "--to", destination, storePath }, timeout: null, updateLockFile: false);
            if (!copy.Succeeded)
            {
                return Fail(node, profile, options.Action, storePath, canary, copy, rolledBack: false);
            }
        }

        _keys.Upload(new[] { node }, uploadAt: "pre-activation");

        string token = RollbackWatchdogGenerator.NewToken();
        ProcessResult prev = _ssh.Run(node, RollbackWatchdogGenerator.RecordPreviousPathScript(token, profile.ProfilePath));
        string previousPath = prev.StandardOutput.Trim().Split('\n', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? string.Empty;

        bool armed = false;
        if (RollbackWatchdogGenerator.ShouldArm(options.Action, magic))
        {
            string activatePrev = RollbackWatchdogGenerator.PreviousActivateCommand(profile, previousPath, options.Action);
            ProcessResult arm = _ssh.Run(
                node,
                RollbackWatchdogGenerator.ArmScript(token, profile.ProfilePath, previousPath, confirmTimeout, activatePrev));
            armed = arm.Succeeded;
            if (!arm.Succeeded)
            {
                return Fail(node, profile, options.Action, storePath, canary, arm, rolledBack: false, previousPath, token);
            }
        }

        string activation = RollbackWatchdogGenerator.ActivationScript(profile, storePath, options.Action);
        ProcessResult activate = _ssh.Run(node, activation, timeout: TimeSpan.FromSeconds(activationTimeout));
        if (!activate.Succeeded)
        {
            bool rolledBack = false;
            if (auto)
            {
                string rollback = RollbackWatchdogGenerator.AutoRollbackScript(
                    profile.ProfilePath,
                    previousPath,
                    RollbackWatchdogGenerator.PreviousActivateCommand(profile, previousPath, options.Action));
                _ssh.Run(node, rollback);
                rolledBack = true;
            }

            return new DotDeployResult
            {
                Node = node,
                Profile = profile.Name,
                Action = options.Action,
                StorePath = storePath,
                PreviousPath = previousPath,
                Token = token,
                MagicRollbackArmed = armed,
                RolledBack = rolledBack,
                Canary = canary,
                ExitCode = activate.TimedOut ? 124 : activate.ExitCode,
                Output = activate.StandardOutput,
                Error = activate.TimedOut ? "Activation timed out." : activate.StandardError,
            };
        }

        bool confirmed = true;
        if (armed)
        {
            ProcessResult confirm = _ssh.Run(
                node,
                RollbackWatchdogGenerator.ConfirmScript(token),
                disableControlMaster: true,
                timeout: TimeSpan.FromSeconds(confirmTimeout));
            confirmed = confirm.Succeeded;
            if (!confirmed)
            {
                return new DotDeployResult
                {
                    Node = node,
                    Profile = profile.Name,
                    Action = options.Action,
                    StorePath = storePath,
                    PreviousPath = previousPath,
                    Token = token,
                    MagicRollbackArmed = true,
                    Confirmed = false,
                    RolledBack = true,
                    Canary = canary,
                    ExitCode = confirm.ExitCode == 0 ? 1 : confirm.ExitCode,
                    Output = confirm.StandardOutput,
                    Error = "Magic rollback confirmation failed on a fresh SSH connection.",
                };
            }
        }

        if (options.HealthCheck is not null && !options.HealthCheck(node))
        {
            if (auto)
            {
                _ssh.Run(
                    node,
                    RollbackWatchdogGenerator.AutoRollbackScript(
                        profile.ProfilePath,
                        previousPath,
                        RollbackWatchdogGenerator.PreviousActivateCommand(profile, previousPath, options.Action)));
            }

            return new DotDeployResult
            {
                Node = node,
                Profile = profile.Name,
                Action = options.Action,
                StorePath = storePath,
                PreviousPath = previousPath,
                Token = token,
                Confirmed = confirmed,
                MagicRollbackArmed = armed,
                RolledBack = auto,
                Canary = canary,
                ExitCode = 1,
                Error = "Health check failed.",
            };
        }

        _keys.Upload(new[] { node }, uploadAt: "post-activation");

        return new DotDeployResult
        {
            Node = node,
            Profile = profile.Name,
            Action = options.Action,
            StorePath = storePath,
            PreviousPath = previousPath,
            Token = token,
            Confirmed = confirmed,
            MagicRollbackArmed = armed,
            Canary = canary,
            ExitCode = 0,
            Output = activate.StandardOutput,
        };
    }

    private string ResolveStorePath(DotFleetNode node, DotFleetProfile profile, IReadOnlyList<DotBuildResult>? buildResults)
    {
        DotBuildResult? existing = buildResults?.FirstOrDefault(result =>
            result.Node.Name == node.Name && result.Profile == profile.Name && result.Succeeded);
        if (existing?.StorePath is string path)
        {
            return path;
        }

        DotBuildResult built = _build.Build(new[] { node }, new[] { profile.Name }, parallel: 1).Single();
        if (!built.Succeeded || string.IsNullOrEmpty(built.StorePath))
        {
            throw new InvalidOperationException($"Failed to build profile '{profile.Name}' for node '{node.Name}': {built.Error}");
        }

        return built.StorePath;
    }

    private static DotDeployResult Fail(
        DotFleetNode node,
        DotFleetProfile profile,
        string action,
        string storePath,
        bool canary,
        ProcessResult result,
        bool rolledBack,
        string? previousPath = null,
        string? token = null)
    {
        return new DotDeployResult
        {
            Node = node,
            Profile = profile.Name,
            Action = action,
            StorePath = storePath,
            PreviousPath = previousPath,
            Token = token,
            Canary = canary,
            RolledBack = rolledBack,
            ExitCode = result.ExitCode,
            Output = result.StandardOutput,
            Error = result.StandardError,
        };
    }
}
