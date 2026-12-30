// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Deploy.Abstractions;

public sealed class SshTarget
{
    public required string Host { get; init; }

    public string User { get; init; } = "root";

    public int Port { get; init; } = 22;

    public IReadOnlyList<string> ExtraOptions { get; init; } = Array.Empty<string>();

    public string Destination => string.IsNullOrEmpty(User) ? Host : $"{User}@{Host}";
}
