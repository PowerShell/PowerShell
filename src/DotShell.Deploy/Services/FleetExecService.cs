// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Diagnostics;
using DotShell.Deploy.Abstractions;
using DotShell.Deploy.Domain;
using DotShell.Deploy.Runtime;

namespace DotShell.Deploy.Services;

public sealed class FleetExecService
{
    private readonly SshCli _ssh;

    public FleetExecService(SshCli ssh)
    {
        _ssh = ssh;
    }

    public IReadOnlyList<DotExecResult> Execute(
        IReadOnlyList<DotFleetNode> nodes,
        string command,
        bool sudo = false,
        int parallel = 8)
    {
        string remote = sudo ? $"sudo -- {command}" : command;
        var results = new DotExecResult[nodes.Count];
        Parallel.For(0, nodes.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, parallel) }, index =>
        {
            var stopwatch = Stopwatch.StartNew();
            ProcessResult result = _ssh.Run(nodes[index], remote);
            stopwatch.Stop();
            results[index] = new DotExecResult
            {
                Node = nodes[index],
                ExitCode = result.ExitCode,
                StdOut = result.StandardOutput,
                StdErr = result.StandardError,
                Duration = result.Duration == TimeSpan.Zero ? stopwatch.Elapsed : result.Duration,
            };
        });

        return results;
    }
}
