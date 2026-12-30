// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Text;
using DotShell.Org.Models;

namespace DotShell.Org.Parser;

public sealed class OrgSerializer
{
    public string Serialize(OrgDocument document)
    {
        var builder = new StringBuilder();
        foreach (OrgKeyword keyword in document.Keywords)
        {
            builder.Append("#+");
            builder.Append(keyword.Key);
            builder.Append(": ");
            builder.Append(keyword.Value);
            builder.Append('\n');
        }

        foreach (string line in document.PreambleLines)
        {
            builder.Append(line);
            builder.Append('\n');
        }

        foreach (OrgNode node in document.Headlines)
        {
            WriteNode(builder, node);
        }

        return builder.ToString();
    }

    public void WriteNode(StringBuilder builder, OrgNode node)
    {
        builder.Append(new string('*', Math.Max(1, node.Level)));
        builder.Append(' ');
        if (!string.IsNullOrEmpty(node.Todo))
        {
            builder.Append(node.Todo);
            builder.Append(' ');
        }

        if (!string.IsNullOrEmpty(node.Priority))
        {
            builder.Append("[#");
            builder.Append(node.Priority);
            builder.Append("] ");
        }

        builder.Append(node.Title);
        if (node.Tags.Count > 0)
        {
            builder.Append(' ');
            builder.Append(':');
            builder.Append(string.Join(':', node.Tags));
            builder.Append(':');
        }

        builder.Append('\n');

        if (node.Planning.HasAny)
        {
            builder.Append(FormatPlanning(node.Planning));
            builder.Append('\n');
        }

        if (node.Properties.Count > 0)
        {
            builder.Append(":PROPERTIES:\n");
            foreach (KeyValuePair<string, string> pair in node.Properties)
            {
                builder.Append(':');
                builder.Append(pair.Key);
                builder.Append(": ");
                builder.Append(pair.Value);
                builder.Append('\n');
            }

            builder.Append(":END:\n");
        }

        if (node.Logbook.Clocks.Count > 0 || node.Logbook.Notes.Count > 0)
        {
            builder.Append(":LOGBOOK:\n");
            foreach (string note in node.Logbook.Notes)
            {
                builder.Append(note);
                builder.Append('\n');
            }

            foreach (OrgClockEntry clock in node.Logbook.Clocks)
            {
                builder.Append(FormatClock(clock));
                builder.Append('\n');
            }

            builder.Append(":END:\n");
        }

        foreach (string line in node.BodyLines)
        {
            builder.Append(line);
            builder.Append('\n');
        }

        foreach (OrgNode child in node.Children)
        {
            WriteNode(builder, child);
        }
    }

    public static string FormatPlanning(OrgPlanning planning)
    {
        var parts = new List<string>();
        if (planning.Scheduled is not null)
        {
            parts.Add("SCHEDULED: " + planning.Scheduled.Raw);
        }

        if (planning.Deadline is not null)
        {
            parts.Add("DEADLINE: " + planning.Deadline.Raw);
        }

        if (planning.Closed is not null)
        {
            parts.Add("CLOSED: " + planning.Closed.Raw);
        }

        return string.Join(' ', parts);
    }

    public static string FormatClock(OrgClockEntry clock)
    {
        if (clock.End is null)
        {
            return "CLOCK: " + clock.Start.Raw;
        }

        TimeSpan duration = clock.Duration ?? (clock.End.Start - clock.Start.Start);
        return $"CLOCK: {clock.Start.Raw}--{clock.End.Raw} =>  {OrgTimestampParser.FormatDuration(duration)}";
    }

    public static string FormatResults(string output)
    {
        var builder = new StringBuilder();
        builder.Append("#+RESULTS:\n");
        string[] lines = output.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        if (lines.Length == 1 && !output.Contains('\n') && !output.Contains('|'))
        {
            builder.Append(": ");
            builder.Append(output.TrimEnd());
            builder.Append('\n');
            return builder.ToString();
        }

        builder.Append("#+BEGIN_EXAMPLE\n");
        foreach (string line in lines)
        {
            builder.Append(line);
            builder.Append('\n');
        }

        builder.Append("#+END_EXAMPLE\n");
        return builder.ToString();
    }
}
