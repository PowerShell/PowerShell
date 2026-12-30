// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Text.Json;
using DotShell.Edit.Abstractions;
using DotShell.Edit.Models;

namespace DotShell.Edit.Services;

public sealed class SearchTextService
{
    private readonly IEditorProcessRunner _runner;

    public SearchTextService(IEditorProcessRunner runner)
    {
        _runner = runner;
    }

    public IReadOnlyList<DotTextMatch> Search(string pattern, string? path, IReadOnlyList<string>? globs, bool caseSensitive)
    {
        if (!_runner.CommandExists("rg"))
        {
            throw new InvalidOperationException("ripgrep (rg) was not found on PATH.");
        }

        var arguments = new List<string> { "--json", "--column" };
        if (!caseSensitive)
        {
            arguments.Add("--ignore-case");
        }

        if (globs is not null)
        {
            foreach (string glob in globs)
            {
                arguments.Add("--glob");
                arguments.Add(glob);
            }
        }

        arguments.Add(pattern);
        if (!string.IsNullOrWhiteSpace(path))
        {
            arguments.Add(path);
        }

        EditorProcessResult result = _runner.Run(new EditorProcessRequest
        {
            FileName = "rg",
            Arguments = arguments,
            Interactive = false,
        });

        if (!result.Succeeded && result.ExitCode != 1)
        {
            throw new InvalidOperationException($"rg failed: {result.StandardError}".Trim());
        }

        return ParseJsonLines(result.StandardOutput);
    }

    internal static IReadOnlyList<DotTextMatch> ParseJsonLines(string output)
    {
        var matches = new List<DotTextMatch>();
        foreach (string line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            using JsonDocument document = JsonDocument.Parse(line);
            JsonElement root = document.RootElement;
            if (!root.TryGetProperty("type", out JsonElement type) || type.GetString() != "match")
            {
                continue;
            }

            JsonElement data = root.GetProperty("data");
            string path = data.GetProperty("path").GetProperty("text").GetString() ?? string.Empty;
            int lineNumber = data.GetProperty("line_number").GetInt32();
            string lineText = data.GetProperty("lines").TryGetProperty("text", out JsonElement text)
                ? text.GetString()?.TrimEnd('\n', '\r') ?? string.Empty
                : string.Empty;

            int column = 1;
            string matchText = string.Empty;
            if (data.TryGetProperty("submatches", out JsonElement submatches) && submatches.GetArrayLength() > 0)
            {
                JsonElement first = submatches[0];
                column = first.GetProperty("start").GetInt32() + 1;
                matchText = first.GetProperty("match").GetProperty("text").GetString() ?? string.Empty;
            }

            matches.Add(new DotTextMatch
            {
                Path = path,
                LineNumber = lineNumber,
                Column = column,
                LineText = lineText,
                MatchText = matchText,
            });
        }

        return matches;
    }
}
