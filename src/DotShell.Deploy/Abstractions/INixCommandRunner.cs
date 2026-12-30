// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Deploy.Abstractions;

/// <summary>
/// Port for Nix / nixos-install / disko CLI invocations used by fleet workflows.
/// </summary>
public interface INixCommandRunner
{
    ProcessResult Run(NixCommandRequest request);
}
