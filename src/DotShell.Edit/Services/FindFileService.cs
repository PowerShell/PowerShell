// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Edit.Abstractions;
using DotShell.Edit.Models;

namespace DotShell.Edit.Services;

public sealed class FindFileService
{
    private readonly IEditorProcessRunner _runner;

    public FindFileService(IEditorProcessRunner runner)
    {
        _runner = runner;
    }

    public IReadOnlyList<DotFileMatch> Find(string? path, string? pattern, IReadOnlyList<string>? extensions, bool hidden)
    {
        string root = Path.GetFullPath(string.IsNullOrWhiteSpace(path) ? Directory.GetCurrentDirectory() : path);
        if (_runner.CommandExists("fd"))
        {
            return FindWithFd(root, pattern, extensions, hidden);
        }

        return FindWithDotNet(root, pattern, extensions, hidden);
    }

    private IReadOnlyList<DotFileMatch> FindWithFd(string root, string? pattern, IReadOnlyList<string>? extensions, bool hidden)
    {
        var arguments = new List<string> { "--color", "never", "--type", "f", "--absolute-path" };
        if (hidden)
        {
            arguments.Add("--hidden");
        }

        if (extensions is not null)
        {
            foreach (string extension in extensions)
            {
                arguments.Add("--extension");
                arguments.Add(extension.TrimStart('.'));
            }
        }

        arguments.Add(string.IsNullOrWhiteSpace(pattern) ? "." : pattern);
        arguments.Add(root);

        EditorProcessResult result = _runner.Run(new EditorProcessRequest
        {
            FileName = "fd",
            Arguments = arguments,
            Interactive = false,
        });

        if (!result.Succeeded && result.ExitCode != 1)
        {
            throw new InvalidOperationException($"fd failed: {result.StandardError}".Trim());
        }

        return ParseLines(result.StandardOutput);
    }

    private static IReadOnlyList<DotFileMatch> FindWithDotNet(string root, string? pattern, IReadOnlyList<string>? extensions, bool hidden)
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = hidden ? 0 : FileAttributes.Hidden,
        };

        IEnumerable<string> files = Directory.Exists(root)
            ? Directory.EnumerateFiles(root, "*", options)
            : File.Exists(root) ? new[] { root } : Array.Empty<string>();

        var matches = new List<DotFileMatch>();
        foreach (string file in files)
        {
            string name = Path.GetFileName(file);
            if (!hidden && name.StartsWith('.'))
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(pattern) && name.IndexOf(pattern, StringComparison.OrdinalIgnoreCase) < 0
                && file.IndexOf(pattern, StringComparison.OrdinalIgnoreCase) < 0)
            {
                continue;
            }

            if (extensions is { Count: > 0 })
            {
                string ext = Path.GetExtension(file).TrimStart('.');
                if (!extensions.Any(candidate => string.Equals(candidate.TrimStart('.'), ext, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }
            }

            matches.Add(ToMatch(file));
        }

        return matches;
    }

    internal static IReadOnlyList<DotFileMatch> ParseLines(string output)
    {
        var matches = new List<DotFileMatch>();
        foreach (string line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            matches.Add(ToMatch(line));
        }

        return matches;
    }

    private static DotFileMatch ToMatch(string path)
    {
        string full = Path.GetFullPath(path);
        return new DotFileMatch
        {
            Path = full,
            FullName = full,
            Name = Path.GetFileName(full),
        };
    }
}
