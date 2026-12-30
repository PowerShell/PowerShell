// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Nix.Abstractions;

namespace DotShell.Nix.Runtime;

/// <summary>
/// Process-wide runner used by cmdlets. Tests replace <see cref="Runner"/>.
/// </summary>
public static class NixRuntime
{
    public static INixCommandRunner Runner { get; set; } = new ProcessNixCommandRunner();
}
