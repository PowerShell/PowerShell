// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Docs.Models;

namespace DotShell.Docs.Abstractions;

/// <summary>
/// Port for converting offline docset HTML into terminal-readable text.
/// </summary>
public interface IDocHtmlRenderer
{
    string Render(string html, DocHtmlRenderOptions options);
}
