// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Org.Abstractions;

namespace DotShell.Org.Runtime;

/// <summary>
/// Process-wide ports used by cmdlets. Tests replace these implementations.
/// </summary>
public static class OrgRuntime
{
    public static IBabelExecutor Babel { get; set; } = new ProcessBabelExecutor();

    public static IOrgClock Clock { get; set; } = new SystemOrgClock();

    public static IOrgFileStore Files { get; set; } = new FileSystemOrgFileStore();
}
