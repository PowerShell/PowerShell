// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Text.Json;
using DotShell.Nix.Abstractions;

namespace DotShell.Nix.Runtime;

public sealed class NixCli
{
    private static readonly string[] ExperimentalFeatures = { "--extra-experimental-features", "nix-command flakes" };

    private readonly INixCommandRunner _runner;

    public NixCli(INixCommandRunner runner)
    {
        _runner = runner;
    }

    public NixCommandResult RunNix(params string[] arguments)
    {
        var args = new List<string>(ExperimentalFeatures.Length + arguments.Length);
        args.AddRange(ExperimentalFeatures);
        args.AddRange(arguments);
        return Run("nix", args);
    }

    public NixCommandResult Run(string fileName, IReadOnlyList<string> arguments, string? workingDirectory = null)
    {
        return _runner.Run(new NixCommandRequest
        {
            FileName = fileName,
            Arguments = arguments,
            WorkingDirectory = workingDirectory,
        });
    }

    public JsonDocument RunNixJson(params string[] arguments)
    {
        NixCommandResult result = RunNix(arguments);
        EnsureSuccess(result, "nix " + string.Join(' ', arguments));
        if (string.IsNullOrWhiteSpace(result.StandardOutput))
        {
            return JsonDocument.Parse("{}");
        }

        return JsonDocument.Parse(result.StandardOutput);
    }

    public static void EnsureSuccess(NixCommandResult result, string command)
    {
        if (!result.Succeeded)
        {
            string detail = string.IsNullOrWhiteSpace(result.StandardError) ? result.StandardOutput : result.StandardError;
            throw new InvalidOperationException($"{command} failed with exit code {result.ExitCode}: {detail}".Trim());
        }
    }
}
