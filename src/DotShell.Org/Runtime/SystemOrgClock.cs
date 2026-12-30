// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Org.Abstractions;

namespace DotShell.Org.Runtime;

public sealed class SystemOrgClock : IOrgClock
{
    public DateTime Now => DateTime.Now;
}
