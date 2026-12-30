// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Diagnostics;
using DotShell.Org.Abstractions;

namespace DotShell.Org.Runtime;

public sealed class ProcessBabelExecutor : IBabelExecutor
{
    public BabelExecutionResult Execute(BabelExecutionRequest request)
    {
        string language = request.Language.Trim().ToLowerInvariant();
        string temp = Path.Combine(Path.GetTempPath(), "dotshell-babel-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            return language switch
            {
                "sh" or "bash" or "shell" => Run("bash", new[] { WriteScript(temp, "block.sh", request.Code) }, request, temp),
                "python" or "python3" => Run(FindPython(), new[] { WriteScript(temp, "block.py", request.Code) }, request, temp),
                "nix" => RunNix(request, temp),
                "dotscript" or "dotshell" or "dotsh" => RunDotShell(request, temp),
                _ => new BabelExecutionResult
                {
                    ExitCode = 1,
                    StandardError = $"Unsupported Babel language '{request.Language}'.",
                },
            };
        }
        finally
        {
            try
            {
                Directory.Delete(temp, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    private static BabelExecutionResult RunNix(BabelExecutionRequest request, string temp)
    {
        string file = WriteScript(temp, "block.nix", request.Code);
        if (CommandExists("nix"))
        {
            return Run("nix", new[] { "eval", "--impure", "--file", file }, request, temp);
        }

        return Run("nix-instantiate", new[] { "--eval", file }, request, temp);
    }

    private static BabelExecutionResult RunDotShell(BabelExecutionRequest request, string temp)
    {
        string file = WriteScript(temp, "block.ds", request.Code);
        string host = CommandExists("dotsh") ? "dotsh" : "pwsh";
        return Run(host, new[] { "-NoLogo", "-NoProfile", "-File", file }, request, temp);
    }

    private static BabelExecutionResult Run(
        string fileName,
        IReadOnlyList<string> arguments,
        BabelExecutionRequest request,
        string workingDirectory)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = fileName,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            WorkingDirectory = request.WorkingDirectory ?? workingDirectory,
        };

        foreach (string argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        foreach (KeyValuePair<string, string> pair in request.Variables)
        {
            startInfo.Environment[pair.Key] = pair.Value;
        }

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"Failed to start '{fileName}'.");
        string stdout = process.StandardOutput.ReadToEnd();
        string stderr = process.StandardError.ReadToEnd();
        process.WaitForExit();
        return new BabelExecutionResult
        {
            ExitCode = process.ExitCode,
            StandardOutput = stdout,
            StandardError = stderr,
        };
    }

    private static string WriteScript(string directory, string name, string code)
    {
        string path = Path.Combine(directory, name);
        File.WriteAllText(path, code);
        return path;
    }

    private static string FindPython() => CommandExists("python3") ? "python3" : "python";

    private static bool CommandExists(string fileName)
    {
        string? path = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrEmpty(path))
        {
            return false;
        }

        foreach (string directory in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            if (File.Exists(Path.Combine(directory, fileName)))
            {
                return true;
            }
        }

        return false;
    }
}
