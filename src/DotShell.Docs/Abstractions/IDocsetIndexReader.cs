// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Docs.Models;

namespace DotShell.Docs.Abstractions;

/// <summary>
/// Port for reading Dash/Zeal <c>docSet.dsidx</c> SQLite indexes.
/// </summary>
public interface IDocsetIndexReader
{
    int CountEntries(string indexPath);

    IReadOnlyList<DocsetIndexHit> Search(string indexPath, string query, IReadOnlyList<string>? types, int limit);
}
