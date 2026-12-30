// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Deploy.Abstractions;

namespace DotShell.Deploy.Runtime;

public sealed class ProcessNixCommandRunner : INixCommandRunner
{
    private static readonly HashSet<string> LockSafeCommands = new(StringComparer.Ordinal)
    {
        "nix",
    };

    private readonly IProcessRunner _processRunner;

    public ProcessNixCommandRunner(IProcessRunner processRunner)
    {
        _processRunner = processRunner;
    }

    public ProcessResult Run(NixCommandRequest request)
    {
        IReadOnlyList<string> arguments = ApplyLockAndSignaturePolicy(request);
        return _processRunner.Run(new ProcessRequest
        {
            FileName = request.FileName,
            Arguments = arguments,
            WorkingDirectory = request.WorkingDirectory,
            Environment = request.Environment,
            StandardInput = request.StandardInput,
            Timeout = request.Timeout,
        });
    }

    internal static IReadOnlyList<string> ApplyLockAndSignaturePolicy(NixCommandRequest request)
    {
        var arguments = new List<string>(request.Arguments);

        foreach (string argument in arguments)
        {
            if (argument.Contains("require-sigs", StringComparison.OrdinalIgnoreCase)
                && (argument.Contains("false", StringComparison.OrdinalIgnoreCase)
                    || argument.Contains("0", StringComparison.Ordinal)))
            {
                throw new InvalidOperationException("DotDeploy never bypasses require-sigs.");
            }

            if (string.Equals(argument, "--no-check-sigs", StringComparison.OrdinalIgnoreCase)
                || string.Equals(argument, "--no-require-sigs", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("DotDeploy never bypasses require-sigs.");
            }
        }

        if (!request.UpdateLockFile
            && LockSafeCommands.Contains(request.FileName)
            && NeedsLockFileGuard(arguments)
            && !arguments.Contains("--no-update-lock-file"))
        {
            int insertAt = arguments.Count > 0 ? 1 : 0;
            if (arguments.Count >= 3
                && arguments[0] == "--extra-experimental-features")
            {
                insertAt = 3;
            }

            arguments.Insert(Math.Min(insertAt, arguments.Count), "--no-update-lock-file");
        }

        return arguments;
    }

    private static bool NeedsLockFileGuard(IReadOnlyList<string> arguments)
    {
        foreach (string argument in arguments)
        {
            if (argument is "eval" or "build" or "copy" or "path-info" or "flake")
            {
                return true;
            }
        }

        return false;
    }
}
