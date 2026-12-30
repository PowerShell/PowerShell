// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Deploy.Abstractions;

/// <summary>
/// Port for SSH execution and stdin uploads. Confirmation handshakes set <see cref="SshCommandRequest.DisableControlMaster"/>.
/// </summary>
public interface ISshCommandRunner
{
    ProcessResult Run(SshCommandRequest request);
}
