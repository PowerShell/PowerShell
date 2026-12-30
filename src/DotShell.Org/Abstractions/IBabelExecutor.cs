// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Org.Abstractions;

/// <summary>
/// Port for executing Org Babel source blocks. Tests substitute a mock implementation.
/// </summary>
public interface IBabelExecutor
{
    BabelExecutionResult Execute(BabelExecutionRequest request);
}
