// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Docs.Abstractions;

/// <summary>
/// Port for opening a local <c>file://</c> documentation URL in a browser.
/// </summary>
public interface IBrowserLauncher
{
    void Open(string uri);
}
