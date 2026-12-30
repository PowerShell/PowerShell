// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Docs.Models;

namespace DotShell.Docs.Abstractions;

/// <summary>
/// Port for scraper HTTP fetches. Tests substitute an offline fake.
/// </summary>
public interface IDocsetHttpClient
{
    HttpFetchResult Get(Uri uri);
}
