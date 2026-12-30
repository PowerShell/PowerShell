// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Edit.Abstractions;
using DotShell.Edit.Models;

namespace DotShell.Edit.Services;

public sealed class FormatService
{
    private readonly IEditorProcessRunner _runner;

    public FormatService(IEditorProcessRunner runner)
    {
        _runner = runner;
    }

    public string? DetectFormatter(string path, string? requested)
    {
        if (!string.IsNullOrWhiteSpace(requested))
        {
            return requested;
        }

        string extension = Path.GetExtension(path).ToLowerInvariant();
        return extension switch
        {
            ".nix" => FirstAvailable("nixfmt", "nixfmt-rfc-style"),
            ".sh" or ".bash" => FirstAvailable("shfmt"),
            ".lua" => FirstAvailable("stylua"),
            ".json" or ".yaml" or ".yml" or ".md" or ".ts" or ".js" or ".tsx" or ".jsx" => FirstAvailable("prettier"),
            ".scala" or ".sc" => FirstAvailable("scalafmt"),
            _ => null,
        };
    }

    public DotFormatResult Format(string path, bool check, string? formatter, bool whatIf)
    {
        string fullPath = Path.GetFullPath(path);
        string? tool = DetectFormatter(fullPath, formatter);
        if (tool is null)
        {
            return new DotFormatResult
            {
                Path = fullPath,
                Formatter = formatter,
                Changed = false,
                Success = false,
                Error = $"No formatter is available for '{fullPath}'.",
            };
        }

        if (!_runner.CommandExists(tool))
        {
            return new DotFormatResult
            {
                Path = fullPath,
                Formatter = tool,
                Changed = false,
                Success = false,
                Error = $"Formatter '{tool}' was not found on PATH.",
            };
        }

        if (whatIf)
        {
            return new DotFormatResult
            {
                Path = fullPath,
                Formatter = tool,
                Changed = false,
                Success = true,
            };
        }

        IReadOnlyList<string> arguments = BuildArguments(tool, fullPath, check);
        EditorProcessResult result = _runner.Run(new EditorProcessRequest
        {
            FileName = tool,
            Arguments = arguments,
            Interactive = false,
        });

        if (check)
        {
            return new DotFormatResult
            {
                Path = fullPath,
                Formatter = tool,
                Changed = !result.Succeeded,
                Success = result.Succeeded,
                Error = result.Succeeded ? null : FirstNonEmpty(result.StandardError, result.StandardOutput, "File is not formatted."),
            };
        }

        return new DotFormatResult
        {
            Path = fullPath,
            Formatter = tool,
            Changed = result.Succeeded,
            Success = result.Succeeded,
            Error = result.Succeeded ? null : FirstNonEmpty(result.StandardError, result.StandardOutput, $"Formatter '{tool}' failed."),
        };
    }

    internal static IReadOnlyList<string> BuildArguments(string formatter, string path, bool check)
    {
        string name = Path.GetFileName(formatter);
        if (name.StartsWith("nixfmt", StringComparison.OrdinalIgnoreCase))
        {
            return check ? new[] { "--check", path } : new[] { path };
        }

        if (name.Equals("shfmt", StringComparison.OrdinalIgnoreCase))
        {
            return check ? new[] { "-d", path } : new[] { "-w", "-i", "2", path };
        }

        if (name.Equals("stylua", StringComparison.OrdinalIgnoreCase))
        {
            return check ? new[] { "--check", path } : new[] { path };
        }

        if (name.Equals("prettier", StringComparison.OrdinalIgnoreCase))
        {
            return check ? new[] { "--check", path } : new[] { "--write", path };
        }

        if (name.Equals("scalafmt", StringComparison.OrdinalIgnoreCase))
        {
            return check ? new[] { "--test", path } : new[] { path };
        }

        return check ? new[] { "--check", path } : new[] { path };
    }

    private string? FirstAvailable(params string[] names)
    {
        foreach (string name in names)
        {
            if (_runner.CommandExists(name))
            {
                return name;
            }
        }

        return names.Length == 0 ? null : names[0];
    }

    private static string FirstNonEmpty(params string[] values)
    {
        foreach (string value in values)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value.Trim();
            }
        }

        return string.Empty;
    }
}
