// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Org.Models;

/// <summary>
/// Structured headline emitted by Get-DotOrgNode.
/// </summary>
public sealed class OrgNode
{
    public string Path { get; set; } = string.Empty;

    public string FilePath => Path;

    public int LineNumber { get; set; }

    public int Level { get; set; }

    public string? Todo { get; set; }

    public string? Priority { get; set; }

    public string Title { get; set; } = string.Empty;

    public List<string> Tags { get; set; } = new();

    public List<string> InheritedTags { get; set; } = new();

    public OrgPlanning Planning { get; set; } = new();

    public OrgTimestamp? Scheduled => Planning.Scheduled;

    public OrgTimestamp? Deadline => Planning.Deadline;

    public OrgTimestamp? Closed => Planning.Closed;

    public Dictionary<string, string> Properties { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public string? Id =>
        Properties.TryGetValue("ID", out string? id) ? id : null;

    public OrgLogbook Logbook { get; set; } = new();

    public string Body { get; set; } = string.Empty;

    public List<string> BodyLines { get; set; } = new();

    public List<string> PreambleLines { get; set; } = new();

    public List<OrgListItem> Lists { get; set; } = new();

    public List<OrgTable> Tables { get; set; } = new();

    public List<OrgLink> Links { get; set; } = new();

    public List<OrgSourceBlock> SourceBlocks { get; set; } = new();

    public string? Cookie { get; set; }

    public int CheckboxDone { get; set; }

    public int CheckboxTotal { get; set; }

    public List<OrgNode> Children { get; set; } = new();

    public bool IsDone { get; set; }
}
