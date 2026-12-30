// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Docs.Abstractions;

/// <summary>
/// Port for parsing and evaluating robots.txt rules.
/// </summary>
public interface IRobotsTxtParser
{
    IRobotsTxtRules Parse(string content);
}

public interface IRobotsTxtRules
{
    bool IsAllowed(Uri uri);
}
