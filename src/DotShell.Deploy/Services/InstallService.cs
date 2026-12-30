// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Deploy.Abstractions;
using DotShell.Deploy.Domain;
using DotShell.Deploy.Runtime;

namespace DotShell.Deploy.Services;

public sealed class InstallService
{
    private readonly NixCli _nix;
    private readonly SshCli _ssh;

    public InstallService(NixCli nix, SshCli ssh)
    {
        _nix = nix;
        _ssh = ssh;
    }

    public DotInstallResult Install(InstallRequest request)
    {
        IReadOnlyList<InstallStep> plan = InstallPlanBuilder.Build(request);
        var completed = new List<string>();
        var output = new System.Text.StringBuilder();
        string? systemPath = null;

        if (request.WhatIf)
        {
            return new DotInstallResult
            {
                TargetHost = request.TargetHost,
                NodeName = request.Node?.Name,
                Steps = plan.Select(step => step.Name).ToList(),
                WhatIf = true,
                VmTest = request.VmTest,
                ExitCode = 0,
                Output = string.Join(Environment.NewLine, plan.Select(step => step.Name + ": " + (step.RemoteCommand ?? string.Join(' ', step.Arguments)))),
            };
        }

        var target = new SshTarget
        {
            Host = request.TargetHost,
            User = request.SshUser,
            Port = request.SshPort,
            ExtraOptions = request.Node?.SshOpts ?? Array.Empty<string>(),
        };

        foreach (InstallStep step in plan)
        {
            completed.Add(step.Name);
            if (step.Kind == "nix")
            {
                var arguments = step.Arguments.Select(argument => argument == "$SYSTEM_PATH" ? (systemPath ?? argument) : argument).ToList();
                // Arguments already include experimental features; call the runner through NixCli.Run for non-eval tools,
                // but nix itself should go through RunNix so lock-file policy stays centralized.
                ProcessResult result;
                if (string.Equals(step.FileName, "nix", StringComparison.Ordinal))
                {
                    IEnumerable<string> nixArgs = arguments.SkipWhile(argument => argument is "--extra-experimental-features" or "nix-command flakes" or "--no-update-lock-file");
                    result = _nix.RunNix(nixArgs.ToArray());
                }
                else
                {
                    result = _nix.Run(step.FileName ?? "nix", arguments);
                }

                output.AppendLine(result.StandardOutput);
                if (!result.Succeeded)
                {
                    return Fail(request, completed, systemPath, result, output.ToString());
                }

                if (step.Name is "local-build" or "remote-build")
                {
                    systemPath = result.StandardOutput.Trim().Split('\n', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
                }
            }
            else if (step.Kind == "ssh-capture")
            {
                ProcessResult result = _ssh.Run(target, step.RemoteCommand ?? "true");
                output.AppendLine(result.StandardOutput);
                if (!result.Succeeded)
                {
                    return Fail(request, completed, systemPath, result, output.ToString());
                }

                if (!string.IsNullOrWhiteSpace(request.GenerateHardwareConfig))
                {
                    string? directory = Path.GetDirectoryName(request.GenerateHardwareConfig);
                    if (!string.IsNullOrEmpty(directory))
                    {
                        Directory.CreateDirectory(directory);
                    }

                    File.WriteAllText(request.GenerateHardwareConfig, result.StandardOutput);
                }
            }
            else
            {
                string command = (step.RemoteCommand ?? "true").Replace("$SYSTEM_PATH", systemPath ?? "$SYSTEM_PATH");
                ProcessResult result = _ssh.Run(target, command);
                output.AppendLine(result.StandardOutput);
                if (!result.Succeeded && step.Name != "unmount")
                {
                    return Fail(request, completed, systemPath, result, output.ToString());
                }

                if (step.Name == "remote-build")
                {
                    systemPath = result.StandardOutput.Trim().Split('\n', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
                }
            }
        }

        return new DotInstallResult
        {
            TargetHost = request.TargetHost,
            NodeName = request.Node?.Name,
            Steps = completed,
            SystemPath = systemPath,
            VmTest = request.VmTest,
            Rebooted = !request.NoReboot && !request.VmTest,
            ExitCode = 0,
            Output = output.ToString(),
        };
    }

    private static DotInstallResult Fail(
        InstallRequest request,
        IReadOnlyList<string> steps,
        string? systemPath,
        ProcessResult result,
        string output)
    {
        return new DotInstallResult
        {
            TargetHost = request.TargetHost,
            NodeName = request.Node?.Name,
            Steps = steps,
            SystemPath = systemPath,
            VmTest = request.VmTest,
            ExitCode = result.ExitCode,
            Output = output,
            Error = result.StandardError,
        };
    }
}
