// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Org.Abstractions;

/// <summary>
/// Clock used for timestamps, agenda windows, and clocking. Tests freeze time.
/// </summary>
public interface IOrgClock
{
    DateTime Now { get; }
}
