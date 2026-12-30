// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Docs.Models;

namespace DotShell.Docs.Abstractions;

/// <summary>
/// Port for writing a Dash <c>searchIndex</c> SQLite database.
/// </summary>
public interface IDocsetIndexWriter
{
    void Write(string indexPath, IReadOnlyList<HtmlSymbol> symbols);
}
