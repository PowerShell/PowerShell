// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Org.Abstractions;
using DotShell.Org.Models;
using DotShell.Org.Parser;

namespace DotShell.Org.Services;

public sealed class OrgTodoService
{
    private readonly OrgWorkspace _workspace;
    private readonly IOrgClock _clock;

    public OrgTodoService(OrgWorkspace workspace, IOrgClock clock)
    {
        _workspace = workspace;
        _clock = clock;
    }

    public OrgTodoChangeResult SetTodo(
        string path,
        string state,
        int? line,
        string? title,
        string? id,
        bool whatIf)
    {
        OrgDocument document = _workspace.Load(path);
        OrgNode node = _workspace.FindHeadline(document, line, title, id);
        string? previous = node.Todo;
        DateTime now = _clock.Now;
        bool repeating = document.TodoConfig.IsDone(state) && HasRepeater(node);

        if (repeating)
        {
            Repeat(node, document.TodoConfig, previous, state, now);
        }
        else
        {
            node.Todo = state;
            node.IsDone = document.TodoConfig.IsDone(state);
            if (node.IsDone)
            {
                node.Planning.Closed = ClosedStamp(now);
            }
            else
            {
                node.Planning.Closed = null;
            }
        }

        if (!whatIf)
        {
            _workspace.Save(document);
        }

        return new OrgTodoChangeResult
        {
            Path = document.Path,
            LineNumber = node.LineNumber,
            Title = node.Title,
            PreviousState = previous,
            NewState = node.Todo,
            Repeated = repeating,
            NextScheduled = node.Scheduled?.Start,
            NextDeadline = node.Deadline?.Start,
        };
    }

    private static bool HasRepeater(OrgNode node) =>
        node.Scheduled?.Repeater is not null || node.Deadline?.Repeater is not null;

    private static void Repeat(OrgNode node, OrgTodoConfig todos, string? previous, string doneState, DateTime now)
    {
        node.Logbook.Notes.Add(
            $"- State \"{doneState}\" from \"{previous ?? todos.DefaultTodo}\" {OrgTimestampParser.Format(now, active: false, includeTime: true)}");

        if (node.Scheduled?.Repeater is OrgRepeater scheduledRepeater)
        {
            DateTime next = OrgTimestampParser.Advance(node.Scheduled.Start, scheduledRepeater, now);
            node.Planning.Scheduled = StampLike(node.Scheduled, next, scheduledRepeater);
        }

        if (node.Deadline?.Repeater is OrgRepeater deadlineRepeater)
        {
            DateTime next = OrgTimestampParser.Advance(node.Deadline.Start, deadlineRepeater, now);
            node.Planning.Deadline = StampLike(node.Deadline, next, deadlineRepeater);
        }

        node.Planning.Closed = null;
        node.Todo = todos.DefaultTodo;
        node.IsDone = false;
    }

    private static OrgTimestamp ClosedStamp(DateTime now)
    {
        string raw = OrgTimestampParser.Format(now, active: false, includeTime: true);
        return OrgTimestampParser.Parse(raw)!;
    }

    private static OrgTimestamp StampLike(OrgTimestamp original, DateTime next, OrgRepeater repeater)
    {
        string raw = OrgTimestampParser.Format(next, original.Active, original.HasTime, repeater);
        return OrgTimestampParser.Parse(raw)!;
    }
}
