// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Text;
using DotShell.Org.Abstractions;
using DotShell.Org.Models;
using DotShell.Org.Parser;
using DotShell.Org.Runtime;

namespace DotShell.Org.Services;

public sealed class OrgCaptureRequest
{
    public string Template { get; init; } = "todo";

    public required string Title { get; init; }

    public string? Body { get; init; }

    public string? Tag { get; init; }

    public string? Priority { get; init; }

    public string? Scheduled { get; init; }

    public string? Deadline { get; init; }

    public string? File { get; init; }

    public string? Url { get; init; }
}

public sealed class OrgCaptureService
{
    private readonly IOrgFileStore _files;
    private readonly IOrgClock _clock;

    public OrgCaptureService(IOrgFileStore files, IOrgClock clock)
    {
        _files = files;
        _clock = clock;
    }

    public OrgCaptureResult Capture(OrgCaptureRequest request, bool whatIf)
    {
        string template = (request.Template ?? "todo").Trim().ToLowerInvariant();
        string path = ResolvePath(template, request.File);
        string text = BuildEntry(template, request);
        if (!whatIf)
        {
            _files.CreateDirectory(Path.GetDirectoryName(path) ?? OrgPaths.Directory);
            string existing = _files.FileExists(path) ? _files.ReadAllText(path) : string.Empty;
            if (existing.Length > 0 && !existing.EndsWith('\n'))
            {
                existing += "\n";
            }

            if (existing.Length > 0 && !existing.EndsWith("\n\n", StringComparison.Ordinal))
            {
                existing += "\n";
            }

            _files.WriteAllText(path, existing + text);
        }

        return new OrgCaptureResult
        {
            Path = path,
            Template = template,
            Title = request.Title,
            Text = text,
        };
    }

    private static string ResolvePath(string template, string? file)
    {
        if (!string.IsNullOrWhiteSpace(file))
        {
            return OrgPaths.Expand(file);
        }

        return template == "journal" ? OrgPaths.JournalFile : OrgPaths.InboxFile;
    }

    private string BuildEntry(string template, OrgCaptureRequest request)
    {
        DateTime now = _clock.Now;
        string stamp = OrgTimestampParser.Format(now, active: false, includeTime: true);
        var builder = new StringBuilder();
        switch (template)
        {
            case "note":
                builder.Append("* ");
                builder.Append(request.Title);
                AppendTags(builder, request.Tag);
                builder.Append('\n');
                builder.Append("  ");
                builder.Append(stamp);
                builder.Append('\n');
                break;
            case "journal":
                builder.Append("* ");
                builder.Append(now.ToString("yyyy-MM-dd dddd"));
                builder.Append('\n');
                builder.Append("** ");
                builder.Append(now.ToString("HH:mm"));
                builder.Append(' ');
                builder.Append(request.Title);
                builder.Append('\n');
                builder.Append("   ");
                builder.Append(stamp);
                builder.Append('\n');
                break;
            case "meeting":
                builder.Append("* TODO Meeting: ");
                builder.Append(request.Title);
                AppendTags(builder, request.Tag);
                builder.Append('\n');
                builder.Append("  SCHEDULED: ");
                builder.Append(FormatPlan(request.Scheduled, now, active: true));
                builder.Append('\n');
                break;
            case "link":
                builder.Append("* ");
                builder.Append(request.Title);
                AppendTags(builder, request.Tag);
                builder.Append('\n');
                string target = string.IsNullOrWhiteSpace(request.Url) ? request.Title : request.Url;
                builder.Append("  [[");
                builder.Append(target);
                builder.Append("][");
                builder.Append(request.Title);
                builder.Append("]]\n");
                builder.Append("  ");
                builder.Append(stamp);
                builder.Append('\n');
                break;
            default:
                builder.Append("* TODO ");
                if (!string.IsNullOrWhiteSpace(request.Priority))
                {
                    builder.Append("[#");
                    builder.Append(request.Priority.TrimStart('#').ToUpperInvariant());
                    builder.Append("] ");
                }

                builder.Append(request.Title);
                AppendTags(builder, request.Tag);
                builder.Append('\n');
                builder.Append("  ");
                builder.Append(stamp);
                builder.Append('\n');
                if (!string.IsNullOrWhiteSpace(request.Scheduled))
                {
                    builder.Append("  SCHEDULED: ");
                    builder.Append(FormatPlan(request.Scheduled, now, active: true));
                    builder.Append('\n');
                }

                if (!string.IsNullOrWhiteSpace(request.Deadline))
                {
                    builder.Append("  DEADLINE: ");
                    builder.Append(FormatPlan(request.Deadline, now, active: true));
                    builder.Append('\n');
                }

                break;
        }

        if (!string.IsNullOrWhiteSpace(request.Body))
        {
            foreach (string line in request.Body.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
            {
                builder.Append("  ");
                builder.Append(line);
                builder.Append('\n');
            }
        }

        return builder.ToString();
    }

    private static void AppendTags(StringBuilder builder, string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag))
        {
            return;
        }

        builder.Append(" :");
        builder.Append(tag.Trim().Trim(':'));
        builder.Append(':');
    }

    private static string FormatPlan(string? value, DateTime fallback, bool active)
    {
        OrgTimestamp? parsed = OrgTimestampParser.Parse(value);
        if (parsed is not null)
        {
            return parsed.Raw;
        }

        if (!string.IsNullOrWhiteSpace(value) && DateTime.TryParse(value, out DateTime date))
        {
            return OrgTimestampParser.Format(date, active, includeTime: date.TimeOfDay != TimeSpan.Zero);
        }

        return OrgTimestampParser.Format(fallback, active, includeTime: false);
    }
}
