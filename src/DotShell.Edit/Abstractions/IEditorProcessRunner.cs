// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Edit.Abstractions;

/// <summary>
/// Port for launching the editor and helper CLIs. Tests substitute a mock implementation.
/// </summary>
public interface IEditorProcessRunner
{
    EditorProcessResult Run(EditorProcessRequest request);

    bool CommandExists(string fileName);
}
