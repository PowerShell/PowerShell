// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Deploy.Abstractions;

/// <summary>
/// Port for local process execution. Tests substitute a mock so workflows never need live hosts.
/// </summary>
public interface IProcessRunner
{
    ProcessResult Run(ProcessRequest request);
}
