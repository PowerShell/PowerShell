// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Edit.Abstractions;

namespace DotShell.Edit.Runtime;

/// <summary>
/// Process-wide runner used by cmdlets. Tests replace <see cref="Runner"/>.
/// </summary>
public static class EditorRuntime
{
    public static IEditorProcessRunner Runner { get; set; } = new ProcessEditorProcessRunner();
}
