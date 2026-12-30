// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Deploy.Abstractions;

namespace DotShell.Deploy.Runtime;

/// <summary>
/// Process-wide ports used by cmdlets. Tests replace the runners.
/// </summary>
public static class DeployRuntime
{
    public static IProcessRunner ProcessRunner { get; set; } = new ProcessRunner();

    public static INixCommandRunner NixRunner { get; set; } = new ProcessNixCommandRunner(ProcessRunner);

    public static ISshCommandRunner SshRunner { get; set; } = new ProcessSshCommandRunner(ProcessRunner);

    public static void Reset()
    {
        ProcessRunner = new ProcessRunner();
        NixRunner = new ProcessNixCommandRunner(ProcessRunner);
        SshRunner = new ProcessSshCommandRunner(ProcessRunner);
    }
}
