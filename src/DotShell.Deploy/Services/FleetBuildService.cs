// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Deploy.Abstractions;
using DotShell.Deploy.Domain;
using DotShell.Deploy.Runtime;

namespace DotShell.Deploy.Services;

public sealed class FleetBuildService
{
    private readonly NixCli _cli;
    private readonly SshCli _ssh;

    public FleetBuildService(NixCli cli, SshCli ssh)
    {
        _cli = cli;
        _ssh = ssh;
    }

    public IReadOnlyList<DotBuildResult> Build(
        IReadOnlyList<DotFleetNode> nodes,
        IReadOnlyList<string>? profiles = null,
        int parallel = 4,
        bool noSubstitute = false)
    {
        var work = new List<(DotFleetNode Node, DotFleetProfile Profile)>();
        foreach (DotFleetNode node in nodes)
        {
            foreach (DotFleetProfile profile in SelectProfiles(node, profiles))
            {
                work.Add((node, profile));
            }
        }

        var results = new DotBuildResult[work.Count];
        Parallel.For(0, work.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, parallel) }, index =>
        {
            results[index] = BuildOne(work[index].Node, work[index].Profile, noSubstitute);
        });

        return results;
    }

    public static IReadOnlyList<DotFleetProfile> SelectProfiles(DotFleetNode node, IReadOnlyList<string>? profiles)
    {
        if (profiles is { Count: > 0 })
        {
            return profiles
                .Where(name => node.Profiles.ContainsKey(name))
                .Select(name => node.Profiles[name])
                .ToList();
        }

        return node.Profiles.Values.ToList();
    }

    private DotBuildResult BuildOne(DotFleetNode node, DotFleetProfile profile, bool noSubstitute)
    {
        if (node.BuildOnTarget)
        {
            ProcessResult remote = _ssh.Run(
                node,
                $"nix --extra-experimental-features 'nix-command flakes' build --no-update-lock-file --no-link --print-out-paths '{profile.Path}'");
            string storePath = remote.StandardOutput.Trim().Split('\n', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? profile.Path;
            return new DotBuildResult
            {
                Node = node,
                Profile = profile.Name,
                StorePath = remote.Succeeded ? storePath : null,
                BuiltOnTarget = true,
                ExitCode = remote.ExitCode,
                Output = remote.StandardOutput,
                Error = remote.StandardError,
            };
        }

        var arguments = new List<string> { "build", "--no-link", "--print-out-paths" };
        if (noSubstitute)
        {
            arguments.Add("--option");
            arguments.Add("substitute");
            arguments.Add("false");
        }

        foreach (string substituter in node.Substituters)
        {
            arguments.Add("--option");
            arguments.Add("extra-substituters");
            arguments.Add(substituter);
        }

        arguments.Add(profile.Path);
        ProcessResult result = _cli.RunNix(arguments, timeout: null, updateLockFile: false);
        string path = result.StandardOutput.Trim().Split('\n', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? string.Empty;
        return new DotBuildResult
        {
            Node = node,
            Profile = profile.Name,
            StorePath = result.Succeeded ? path : null,
            ExitCode = result.ExitCode,
            Output = result.StandardOutput,
            Error = result.StandardError,
        };
    }
}
