// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Org.Abstractions;
using DotShell.Org.Models;
using DotShell.Org.Parser;

namespace DotShell.Org.Services;

public sealed class OrgBabelService
{
    private readonly OrgWorkspace _workspace;
    private readonly IBabelExecutor _executor;

    public OrgBabelService(OrgWorkspace workspace, IBabelExecutor executor)
    {
        _workspace = workspace;
        _executor = executor;
    }

    public IReadOnlyList<OrgBabelResult> Execute(
        string? path,
        string? name,
        string? language,
        bool updateResults,
        bool whatIf)
    {
        var results = new List<OrgBabelResult>();
        foreach (string file in _workspace.ResolveFiles(path))
        {
            OrgDocument document = _workspace.Load(file);
            bool changed = false;
            var preamble = new OrgNode
            {
                Path = file,
                BodyLines = document.PreambleLines.ToList(),
                SourceBlocks = document.SourceBlocks,
            };

            foreach (OrgNode node in new[] { preamble }.Concat(document.Flatten()))
            {
                foreach (OrgSourceBlock block in node.SourceBlocks)
                {
                    if (!string.IsNullOrWhiteSpace(name) &&
                        !string.Equals(block.Name, name, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (!string.IsNullOrWhiteSpace(language) &&
                        !string.Equals(block.Language, language, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    BabelExecutionResult execution = whatIf
                        ? new BabelExecutionResult { ExitCode = 0, StandardOutput = string.Empty }
                        : _executor.Execute(new BabelExecutionRequest
                        {
                            Language = block.Language,
                            Code = ApplyVariables(block),
                            Variables = block.Arguments
                                .Where(pair => !pair.Key.Equals("var", StringComparison.OrdinalIgnoreCase))
                                .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase),
                            WorkingDirectory = Path.GetDirectoryName(file),
                        });

                    string output = execution.Succeeded
                        ? execution.StandardOutput.TrimEnd()
                        : execution.StandardError.TrimEnd();

                    if (updateResults && !whatIf)
                    {
                        UpsertResults(node, block, output);
                        changed = true;
                    }

                    results.Add(new OrgBabelResult
                    {
                        Path = file,
                        Name = block.Name,
                        Language = block.Language,
                        ExitCode = execution.ExitCode,
                        Output = output,
                        UpdatedResults = updateResults && !whatIf,
                    });
                }
            }

            if (changed)
            {
                document.PreambleLines.Clear();
                document.PreambleLines.AddRange(preamble.BodyLines);
            }

            if (changed)
            {
                _workspace.Save(document);
            }
        }

        return results;
    }

    private static string ApplyVariables(OrgSourceBlock block)
    {
        if (!block.Arguments.TryGetValue("var", out string? vars) || string.IsNullOrWhiteSpace(vars))
        {
            return block.Code;
        }

        return block.Code;
    }

    internal static void UpsertResults(OrgNode node, OrgSourceBlock block, string output)
    {
        int end = Math.Min(block.EndLine, node.BodyLines.Count - 1);
        int insertAt = end + 1;
        if (insertAt < node.BodyLines.Count &&
            node.BodyLines[insertAt].TrimStart().StartsWith("#+RESULTS:", StringComparison.OrdinalIgnoreCase))
        {
            int removeUntil = insertAt + 1;
            while (removeUntil < node.BodyLines.Count &&
                   !HeadlineOrBlock(node.BodyLines[removeUntil]) &&
                   (node.BodyLines[removeUntil].StartsWith(':') ||
                    node.BodyLines[removeUntil].TrimStart().StartsWith("#+", StringComparison.OrdinalIgnoreCase) ||
                    string.IsNullOrWhiteSpace(node.BodyLines[removeUntil]) ||
                    node.BodyLines[removeUntil].StartsWith('|')))
            {
                if (string.IsNullOrWhiteSpace(node.BodyLines[removeUntil]) && removeUntil > insertAt + 1)
                {
                    break;
                }

                removeUntil++;
            }

            node.BodyLines.RemoveRange(insertAt, removeUntil - insertAt);
        }

        string formatted = OrgSerializer.FormatResults(output).TrimEnd('\n');
        node.BodyLines.InsertRange(insertAt, formatted.Split('\n'));
        node.Body = string.Join('\n', node.BodyLines);
        block.Results = output;
    }

    private static bool HeadlineOrBlock(string line) =>
        line.StartsWith('*') ||
        line.TrimStart().StartsWith("#+BEGIN_SRC", StringComparison.OrdinalIgnoreCase);
}
