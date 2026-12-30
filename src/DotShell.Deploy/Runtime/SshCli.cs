// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Deploy.Abstractions;
using DotShell.Deploy.Domain;

namespace DotShell.Deploy.Runtime;

public sealed class SshCli
{
    private readonly ISshCommandRunner _runner;

    public SshCli(ISshCommandRunner runner)
    {
        _runner = runner;
    }

    public static SshTarget TargetFor(DotFleetNode node, string? hostOverride = null, int? portOverride = null)
    {
        return new SshTarget
        {
            Host = hostOverride ?? node.Hostname,
            User = node.SshUser,
            Port = portOverride ?? node.SshPort,
            ExtraOptions = node.SshOpts,
        };
    }

    public ProcessResult Run(
        DotFleetNode node,
        string remoteCommand,
        byte[]? stdin = null,
        bool disableControlMaster = false,
        TimeSpan? timeout = null,
        string? hostOverride = null,
        int? portOverride = null)
    {
        return _runner.Run(new SshCommandRequest
        {
            Target = TargetFor(node, hostOverride, portOverride),
            RemoteCommand = remoteCommand,
            StandardInput = stdin,
            DisableControlMaster = disableControlMaster,
            Timeout = timeout,
        });
    }

    public ProcessResult Run(SshTarget target, string remoteCommand, byte[]? stdin = null, bool disableControlMaster = false, TimeSpan? timeout = null)
    {
        return _runner.Run(new SshCommandRequest
        {
            Target = target,
            RemoteCommand = remoteCommand,
            StandardInput = stdin,
            DisableControlMaster = disableControlMaster,
            Timeout = timeout,
        });
    }
}
