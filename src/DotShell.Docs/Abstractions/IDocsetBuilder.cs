// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Docs.Models;

namespace DotShell.Docs.Abstractions;

/// <summary>
/// Port for building a Dash/Zeal <c>.docset</c> bundle from a documentation website.
/// </summary>
public interface IDocsetBuilder
{
    DocsetBuildResult Build(DocsetBuildRequest request, Action<int, string>? progress = null);
}
