// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Deploy.Abstractions;
using DotShell.Deploy.Domain;
using DotShell.Deploy.Runtime;

namespace DotShell.Deploy.Services;

public sealed class UndoDeploymentService
{
    private readonly SshCli _ssh;

    public UndoDeploymentService(SshCli ssh)
    {
        _ssh = ssh;
    }

    public IReadOnlyList<DotDeployResult> Undo(
        IReadOnlyList<DotFleetNode> nodes,
        string profileName = "system",
        int? generation = null,
        bool whatIf = false)
    {
        var results = new List<DotDeployResult>();
        foreach (DotFleetNode node in nodes)
        {
            if (!node.Profiles.TryGetValue(profileName, out DotFleetProfile? profile))
            {
                results.Add(new DotDeployResult
                {
                    Node = node,
                    Profile = profileName,
                    Action = "undo",
                    ExitCode = 1,
                    Error = $"Profile '{profileName}' was not found on node '{node.Name}'.",
                });
                continue;
            }

            string script = RollbackWatchdogGenerator.UndoScript(profile, generation);
            if (whatIf)
            {
                results.Add(new DotDeployResult
                {
                    Node = node,
                    Profile = profile.Name,
                    Action = "undo",
                    ExitCode = 0,
                    Output = script,
                });
                continue;
            }

            ProcessResult result = _ssh.Run(node, script);
            results.Add(new DotDeployResult
            {
                Node = node,
                Profile = profile.Name,
                Action = "undo",
                RolledBack = result.Succeeded,
                ExitCode = result.ExitCode,
                Output = result.StandardOutput,
                Error = result.StandardError,
            });
        }

        return results;
    }
}
