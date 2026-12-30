// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Edit.Abstractions;

namespace DotShell.Edit.Services;

public sealed class EditorLaunchRequest
{
    public IReadOnlyList<string> Paths { get; init; } = Array.Empty<string>();

    public int? Line { get; init; }

    public bool Diff { get; init; }

    public bool ReadOnly { get; init; }

    public bool NoTree { get; init; }

    public string? Editor { get; init; }

    public string? WorkingDirectory { get; init; }
}

public sealed class EditorLaunchService
{
    private static readonly string[] FallbackEditors = { "dotshell-editor", "nvim", "vi" };

    private readonly IEditorProcessRunner _runner;

    public EditorLaunchService(IEditorProcessRunner runner)
    {
        _runner = runner;
    }

    public string ResolveEditor(string? requested)
    {
        if (!string.IsNullOrWhiteSpace(requested))
        {
            return requested;
        }

        if (_runner.CommandExists("dotshell-editor"))
        {
            return "dotshell-editor";
        }

        foreach (string variable in new[] { "DOTSHELL_EDITOR", "EDITOR" })
        {
            string? value = Environment.GetEnvironmentVariable(variable);
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value;
            }
        }

        foreach (string candidate in FallbackEditors)
        {
            if (_runner.CommandExists(candidate))
            {
                return candidate;
            }
        }

        throw new InvalidOperationException("No editor found. Install dotshell-editor or set DOTSHELL_EDITOR / EDITOR.");
    }

    public IReadOnlyList<string> BuildArguments(EditorLaunchRequest request)
    {
        if (request.Diff && request.Paths.Count < 2)
        {
            throw new ArgumentException("Diff mode requires at least two paths.", nameof(request));
        }

        var arguments = new List<string>();
        if (request.Diff)
        {
            arguments.Add("-d");
        }

        if (request.ReadOnly)
        {
            arguments.Add("-R");
        }

        if (request.Line is int line && line > 0)
        {
            arguments.Add("+" + line.ToString());
        }

        arguments.AddRange(request.Paths);
        return arguments;
    }

    public EditorProcessResult Launch(EditorLaunchRequest request)
    {
        string editor = ResolveEditor(request.Editor);
        var environment = new Dictionary<string, string>(StringComparer.Ordinal);
        if (request.NoTree)
        {
            environment["DOTSHELL_EDITOR_NO_TREE"] = "1";
        }

        return _runner.Run(new EditorProcessRequest
        {
            FileName = editor,
            Arguments = BuildArguments(request),
            WorkingDirectory = request.WorkingDirectory,
            Environment = environment.Count == 0 ? null : environment,
            Interactive = true,
        });
    }
}
