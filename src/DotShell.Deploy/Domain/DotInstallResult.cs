// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Deploy.Domain;

public sealed class DotInstallResult
{
    public required string TargetHost { get; init; }

    public string? NodeName { get; init; }

    public IReadOnlyList<string> Steps { get; init; } = Array.Empty<string>();

    public string? SystemPath { get; init; }

    public bool WhatIf { get; init; }

    public bool VmTest { get; init; }

    public bool Rebooted { get; init; }

    public int ExitCode { get; init; }

    public string Output { get; init; } = string.Empty;

    public string Error { get; init; } = string.Empty;

    public bool Succeeded => ExitCode == 0;
}
