// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Text;
using DotShell.Deploy.Abstractions;
using DotShell.Deploy.Domain;
using DotShell.Deploy.Runtime;

namespace DotShell.Deploy.Services;

public sealed class KeyMaterialResolver
{
    private readonly NixCli _cli;
    private readonly IProcessRunner _processRunner;

    public KeyMaterialResolver(NixCli cli, IProcessRunner processRunner)
    {
        _cli = cli;
        _processRunner = processRunner;
    }

    public byte[] Resolve(DotFleetNode node, DotFleetKey key)
    {
        if (string.Equals(key.Source, "keyFile", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrEmpty(key.KeyFile) || !File.Exists(key.KeyFile))
            {
                throw new FileNotFoundException($"Key file for '{key.Name}' was not found.", key.KeyFile);
            }

            return File.ReadAllBytes(key.KeyFile);
        }

        if (string.Equals(key.Source, "keyCommand", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrEmpty(key.KeyCommand))
            {
                throw new InvalidOperationException($"Key '{key.Name}' is missing keyCommand.");
            }

            ProcessResult result = _processRunner.Run(new ProcessRequest
            {
                FileName = "/bin/sh",
                Arguments = new[] { "-c", key.KeyCommand },
            });
            NixCli.EnsureSuccess(result, $"keyCommand for {key.Name}");
            return Encoding.UTF8.GetBytes(result.StandardOutput);
        }

        ProcessResult eval = _cli.RunNix("eval", "--raw", $"{node.Flake}#dotDeploy.nodes.{node.Name}.keys.{key.Name}.text");
        NixCli.EnsureSuccess(eval, $"eval key text for {key.Name}");
        return Encoding.UTF8.GetBytes(eval.StandardOutput);
    }
}
