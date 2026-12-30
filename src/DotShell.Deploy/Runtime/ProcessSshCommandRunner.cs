// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Deploy.Abstractions;

namespace DotShell.Deploy.Runtime;

public sealed class ProcessSshCommandRunner : ISshCommandRunner
{
    private readonly IProcessRunner _processRunner;

    public ProcessSshCommandRunner(IProcessRunner processRunner)
    {
        _processRunner = processRunner;
    }

    public ProcessResult Run(SshCommandRequest request)
    {
        return _processRunner.Run(new ProcessRequest
        {
            FileName = "ssh",
            Arguments = BuildArguments(request),
            StandardInput = request.StandardInput,
            Timeout = request.Timeout,
        });
    }

    internal static IReadOnlyList<string> BuildArguments(SshCommandRequest request)
    {
        var arguments = new List<string>
        {
            "-o", "BatchMode=yes",
            "-p", request.Target.Port.ToString(),
        };

        if (request.DisableControlMaster)
        {
            arguments.Add("-o");
            arguments.Add("ControlPath=none");
            arguments.Add("-o");
            arguments.Add("ControlMaster=no");
        }

        foreach (string option in request.Target.ExtraOptions)
        {
            arguments.Add("-o");
            arguments.Add(option);
        }

        if (request.ExtraSshOptions is not null)
        {
            arguments.AddRange(request.ExtraSshOptions);
        }

        arguments.Add(request.Target.Destination);
        arguments.Add(request.RemoteCommand);
        return arguments;
    }
}
