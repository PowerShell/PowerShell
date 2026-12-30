// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Docs.Abstractions;

/// <summary>
/// Port for HTTP catalog and archive downloads. Tests substitute a fake with zero network calls.
/// </summary>
public interface IDocsetCatalogClient
{
    string DownloadString(Uri uri);

    void DownloadFile(Uri uri, string destinationPath);
}
