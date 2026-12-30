// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Org.Models;

public sealed class OrgDocument
{
    public string Path { get; set; } = string.Empty;

    public List<OrgKeyword> Keywords { get; } = new();

    public List<string> FileTags { get; } = new();

    public OrgTodoConfig TodoConfig { get; set; } = OrgTodoConfig.Parse(null);

    public List<string> PreambleLines { get; } = new();

    public List<OrgNode> Headlines { get; } = new();

    public List<OrgSourceBlock> SourceBlocks { get; } = new();

    public List<OrgTable> Tables { get; } = new();

    public string? Title => Keyword("TITLE");

    public string? Author => Keyword("AUTHOR");

    public string? Keyword(string key) =>
        Keywords.FirstOrDefault(k => string.Equals(k.Key, key, StringComparison.OrdinalIgnoreCase))?.Value;

    public IEnumerable<OrgNode> Flatten()
    {
        foreach (OrgNode node in Headlines)
        {
            yield return node;
            foreach (OrgNode child in Flatten(node))
            {
                yield return child;
            }
        }
    }

    private static IEnumerable<OrgNode> Flatten(OrgNode node)
    {
        foreach (OrgNode child in node.Children)
        {
            yield return child;
            foreach (OrgNode nested in Flatten(child))
            {
                yield return nested;
            }
        }
    }
}
