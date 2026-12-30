// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Docs.Abstractions;

/// <summary>
/// Port for extracting <c>.tgz</c>, <c>.tar.gz</c>, and <c>.zip</c> docset archives.
/// Implementations must reject zip-slip and tar path traversal.
/// </summary>
public interface IDocsetArchiveExtractor
{
    /// <summary>
    /// Extracts <paramref name="archivePath"/> into <paramref name="destinationDirectory"/>
    /// and returns the path of the extracted <c>.docset</c> bundle.
    /// </summary>
    string Extract(string archivePath, string destinationDirectory);
}
