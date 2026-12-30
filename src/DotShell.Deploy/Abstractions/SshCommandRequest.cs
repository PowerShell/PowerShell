// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Deploy.Abstractions;

public sealed class SshCommandRequest
{
    public required SshTarget Target { get; init; }

    public required string RemoteCommand { get; init; }

    public byte[]? StandardInput { get; init; }

    public bool DisableControlMaster { get; init; }

    public TimeSpan? Timeout { get; init; }

    public IReadOnlyList<string>? ExtraSshOptions { get; init; }
}
