// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Org.Models;

public sealed class OrgTodoConfig
{
    public List<string> TodoStates { get; } = new();

    public List<string> DoneStates { get; } = new();

    public IEnumerable<string> AllStates => TodoStates.Concat(DoneStates);

    public string DefaultTodo => TodoStates.Count > 0 ? TodoStates[0] : "TODO";

    public bool IsTodo(string? keyword) =>
        keyword is not null && TodoStates.Contains(keyword, StringComparer.OrdinalIgnoreCase);

    public bool IsDone(string? keyword) =>
        keyword is not null && DoneStates.Contains(keyword, StringComparer.OrdinalIgnoreCase);

    public bool IsKnown(string? keyword) => IsTodo(keyword) || IsDone(keyword);

    public static OrgTodoConfig Parse(string? spec)
    {
        var config = new OrgTodoConfig();
        string text = string.IsNullOrWhiteSpace(spec)
            ? "TODO IN-PROGRESS WAITING | DONE CANCELED"
            : spec.Trim();

        string[] parts = text.Split('|', 2, StringSplitOptions.TrimEntries);
        AddKeywords(config.TodoStates, parts[0]);
        if (parts.Length > 1)
        {
            AddKeywords(config.DoneStates, parts[1]);
        }
        else if (config.TodoStates.Count > 1)
        {
            string last = config.TodoStates[^1];
            config.TodoStates.RemoveAt(config.TodoStates.Count - 1);
            config.DoneStates.Add(last);
        }

        if (config.TodoStates.Count == 0)
        {
            config.TodoStates.Add("TODO");
        }

        if (config.DoneStates.Count == 0)
        {
            config.DoneStates.Add("DONE");
        }

        return config;
    }

    private static void AddKeywords(List<string> target, string text)
    {
        foreach (string token in text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            string keyword = token;
            int paren = keyword.IndexOf('(');
            if (paren > 0)
            {
                keyword = keyword[..paren];
            }

            if (!target.Contains(keyword, StringComparer.OrdinalIgnoreCase))
            {
                target.Add(keyword);
            }
        }
    }
}
