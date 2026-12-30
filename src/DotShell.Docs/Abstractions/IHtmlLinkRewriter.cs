// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Docs.Abstractions;

/// <summary>
/// Port for rewriting crawled documentation links to relative offline paths.
/// </summary>
public interface IHtmlLinkRewriter
{
    string Rewrite(string html, Uri pageUrl, IReadOnlyDictionary<string, string> urlToRelativePath);
}
