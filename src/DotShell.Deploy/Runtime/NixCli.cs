// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Text.Json;
using DotShell.Deploy.Abstractions;

namespace DotShell.Deploy.Runtime;

public sealed class NixCli
{
    private static readonly string[] ExperimentalFeatures = { "--extra-experimental-features", "nix-command flakes" };

    private readonly INixCommandRunner _runner;

    public NixCli(INixCommandRunner runner)
    {
        _runner = runner;
    }

    public ProcessResult RunNix(params string[] arguments) => RunNix((IReadOnlyList<string>)arguments, timeout: null, updateLockFile: false);

    public ProcessResult RunNix(IReadOnlyList<string> arguments, TimeSpan? timeout, bool updateLockFile)
    {
        var args = new List<string>(ExperimentalFeatures.Length + arguments.Count + 1);
        args.AddRange(ExperimentalFeatures);
        if (!updateLockFile && !arguments.Contains("--no-update-lock-file"))
        {
            args.Add("--no-update-lock-file");
        }

        args.AddRange(arguments);
        return _runner.Run(new NixCommandRequest
        {
            FileName = "nix",
            Arguments = args,
            Timeout = timeout,
            UpdateLockFile = updateLockFile,
        });
    }

    public ProcessResult Run(string fileName, IReadOnlyList<string> arguments, TimeSpan? timeout = null)
    {
        return _runner.Run(new NixCommandRequest
        {
            FileName = fileName,
            Arguments = arguments,
            Timeout = timeout,
        });
    }

    public JsonDocument RunNixJson(params string[] arguments)
    {
        ProcessResult result = RunNix(arguments);
        EnsureSuccess(result, "nix " + string.Join(' ', arguments));
        if (string.IsNullOrWhiteSpace(result.StandardOutput))
        {
            return JsonDocument.Parse("{}");
        }

        return JsonDocument.Parse(result.StandardOutput);
    }

    public static void EnsureSuccess(ProcessResult result, string command)
    {
        if (!result.Succeeded)
        {
            string detail = string.IsNullOrWhiteSpace(result.StandardError) ? result.StandardOutput : result.StandardError;
            throw new InvalidOperationException($"{command} failed with exit code {result.ExitCode}: {detail}".Trim());
        }
    }
}
