// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Org.Models;

namespace DotShell.Org.Services;

public sealed class OrgQuery
{
    public string? Todo { get; init; }

    public string? Tag { get; init; }

    public string? Priority { get; init; }

    public string? Property { get; init; }

    public bool Scheduled { get; init; }

    public bool Deadline { get; init; }

    public int? Level { get; init; }

    public string? Search { get; init; }
}

public sealed class OrgQueryService
{
    private readonly OrgWorkspace _workspace;

    public OrgQueryService(OrgWorkspace workspace)
    {
        _workspace = workspace;
    }

    public IReadOnlyList<OrgNode> Query(string? path, OrgQuery query)
    {
        var results = new List<OrgNode>();
        foreach (OrgDocument document in _workspace.LoadMany(path))
        {
            foreach (OrgNode node in document.Flatten())
            {
                if (Matches(node, query))
                {
                    results.Add(node);
                }
            }
        }

        return results;
    }

    internal static bool Matches(OrgNode node, OrgQuery query)
    {
        if (!string.IsNullOrWhiteSpace(query.Todo) &&
            !string.Equals(node.Todo, query.Todo, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(query.Tag) &&
            !node.InheritedTags.Contains(query.Tag, StringComparer.OrdinalIgnoreCase) &&
            !node.Tags.Contains(query.Tag, StringComparer.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(query.Priority) &&
            !string.Equals(node.Priority, query.Priority.TrimStart('#'), StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(query.Property) && !MatchesProperty(node, query.Property))
        {
            return false;
        }

        if (query.Scheduled && node.Scheduled is null)
        {
            return false;
        }

        if (query.Deadline && node.Deadline is null)
        {
            return false;
        }

        if (query.Level is > 0 && node.Level != query.Level)
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            string haystack = node.Title + "\n" + node.Body + "\n" + string.Join(' ', node.InheritedTags);
            if (haystack.IndexOf(query.Search, StringComparison.OrdinalIgnoreCase) < 0)
            {
                return false;
            }
        }

        return true;
    }

    private static bool MatchesProperty(OrgNode node, string property)
    {
        string[] parts = property.Split('=', 2, StringSplitOptions.TrimEntries);
        if (parts.Length == 1)
        {
            return node.Properties.ContainsKey(parts[0]);
        }

        return node.Properties.TryGetValue(parts[0], out string? value) &&
               string.Equals(value, parts[1], StringComparison.OrdinalIgnoreCase);
    }
}
