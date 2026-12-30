// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Nix.Abstractions;

/// <summary>
/// Port for invoking the Nix / NixOS CLI. Tests substitute a mock implementation.
/// </summary>
public interface INixCommandRunner
{
    NixCommandResult Run(NixCommandRequest request);
}
