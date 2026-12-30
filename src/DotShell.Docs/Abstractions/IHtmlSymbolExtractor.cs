// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Docs.Models;

namespace DotShell.Docs.Abstractions;

/// <summary>
/// Port for extracting Dash searchIndex symbols from an HTML page.
/// </summary>
public interface IHtmlSymbolExtractor
{
    IReadOnlyList<HtmlSymbol> Extract(string html, string relativePath);
}
