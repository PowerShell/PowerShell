// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Management.Automation;
using DotShell.Deploy.Domain;
using DotShell.Deploy.Runtime;
using DotShell.Deploy.Services;

namespace DotShell.Deploy.Cmdlets;

internal static class CmdletServices
{
    internal static NixCli Nix() => new(DeployRuntime.NixRunner);

    internal static SshCli Ssh() => new(DeployRuntime.SshRunner);

    internal static FleetBuildService Build() => new(Nix(), Ssh());

    internal static KeyUploadService Keys() => new(Ssh(), new KeyMaterialResolver(Nix(), DeployRuntime.ProcessRunner));

    internal static DeployService Deploy() => new(Nix(), Ssh(), Build(), Keys());

    internal static bool IsWhatIf(PSCmdlet cmdlet) =>
        cmdlet.MyInvocation.BoundParameters.ContainsKey("WhatIf");

    internal static IReadOnlyList<DotFleetNode> ResolveNodes(
        PSCmdlet cmdlet,
        DotFleetNode[]? nodes,
        string flake,
        string[]? names = null,
        string[]? tags = null,
        string[]? excludeTags = null)
    {
        if (nodes is { Length: > 0 })
        {
            return nodes;
        }

        return new FleetDiscoveryService(Nix()).GetNodes(flake, names, tags, excludeTags);
    }
}

[Cmdlet(VerbsCommon.Get, "DotFleetNode")]
[OutputType(typeof(DotFleetNode))]
public sealed class GetDotFleetNodeCommand : PSCmdlet
{
    [Parameter(Position = 0)]
    public string Flake { get; set; } = ".";

    [Parameter]
    public string[]? Name { get; set; }

    [Parameter]
    public string[]? Tag { get; set; }

    [Parameter]
    public string[]? ExcludeTag { get; set; }

    protected override void ProcessRecord()
    {
        foreach (DotFleetNode node in new FleetDiscoveryService(CmdletServices.Nix()).GetNodes(Flake, Name, Tag, ExcludeTag))
        {
            WriteObject(node);
        }
    }
}

[Cmdlet(VerbsLifecycle.Build, "DotFleet")]
[OutputType(typeof(DotBuildResult))]
public sealed class BuildDotFleetCommand : PSCmdlet
{
    [Parameter(ValueFromPipeline = true, ValueFromPipelineByPropertyName = true)]
    public DotFleetNode[]? Node { get; set; }

    [Parameter]
    public string[]? Profile { get; set; }

    [Parameter]
    public int Parallel { get; set; } = 4;

    [Parameter]
    public SwitchParameter NoSubstitute { get; set; }

    [Parameter]
    public string Flake { get; set; } = ".";

    private readonly List<DotFleetNode> _nodes = new();

    protected override void ProcessRecord()
    {
        if (Node is { Length: > 0 })
        {
            _nodes.AddRange(Node);
        }
    }

    protected override void EndProcessing()
    {
        IReadOnlyList<DotFleetNode> nodes = _nodes.Count > 0
            ? _nodes
            : CmdletServices.ResolveNodes(this, null, Flake);

        foreach (DotBuildResult result in CmdletServices.Build().Build(nodes, Profile, Parallel, NoSubstitute))
        {
            WriteObject(result);
        }
    }
}

[Cmdlet(VerbsLifecycle.Invoke, "DotFleetCommand")]
[OutputType(typeof(DotExecResult))]
public sealed class InvokeDotFleetCommand : PSCmdlet
{
    [Parameter(Mandatory = true, ValueFromPipeline = true, ValueFromPipelineByPropertyName = true)]
    public DotFleetNode[] Node { get; set; } = Array.Empty<DotFleetNode>();

    [Parameter(Mandatory = true, Position = 0)]
    public string Command { get; set; } = string.Empty;

    [Parameter]
    public SwitchParameter Sudo { get; set; }

    [Parameter]
    public int Parallel { get; set; } = 8;

    private readonly List<DotFleetNode> _nodes = new();

    protected override void ProcessRecord()
    {
        _nodes.AddRange(Node);
    }

    protected override void EndProcessing()
    {
        foreach (DotExecResult result in new FleetExecService(CmdletServices.Ssh()).Execute(_nodes, Command, Sudo, Parallel))
        {
            WriteObject(result);
        }
    }
}

[Cmdlet("Upload", "DotFleetKey")]
[OutputType(typeof(DotKeyUploadResult))]
public sealed class UploadDotFleetKeyCommand : PSCmdlet
{
    [Parameter(Mandatory = true, ValueFromPipeline = true, ValueFromPipelineByPropertyName = true)]
    public DotFleetNode[] Node { get; set; } = Array.Empty<DotFleetNode>();

    [Parameter]
    public string[]? KeyName { get; set; }

    [Parameter]
    public SwitchParameter Force { get; set; }

    private readonly List<DotFleetNode> _nodes = new();

    protected override void ProcessRecord()
    {
        _nodes.AddRange(Node);
    }

    protected override void EndProcessing()
    {
        foreach (DotKeyUploadResult result in CmdletServices.Keys().Upload(_nodes, KeyName, Force))
        {
            WriteObject(result);
        }
    }
}

[Cmdlet("Deploy", "DotFleet", SupportsShouldProcess = true, DefaultParameterSetName = "Node")]
[Alias("Publish-DotFleet")]
[OutputType(typeof(DotDeployResult))]
public sealed class DeployDotFleetCommand : PSCmdlet
{
    [Parameter(ValueFromPipeline = true, ValueFromPipelineByPropertyName = true, ParameterSetName = "Node")]
    public DotFleetNode[]? Node { get; set; }

    [Parameter(ValueFromPipeline = true, ValueFromPipelineByPropertyName = true, ParameterSetName = "BuildResult")]
    public DotBuildResult[]? BuildResult { get; set; }

    [Parameter]
    public string[]? Profile { get; set; }

    [Parameter]
    [ValidateSet("switch", "boot", "test", "dry-activate")]
    public string Action { get; set; } = "switch";

    [Parameter]
    public SwitchParameter Canary { get; set; }

    [Parameter]
    public int CanaryCount { get; set; } = 1;

    [Parameter]
    public bool? MagicRollback { get; set; }

    [Parameter]
    public bool? AutoRollback { get; set; }

    [Parameter]
    public int? ConfirmTimeout { get; set; }

    [Parameter]
    public int? ActivationTimeout { get; set; }

    [Parameter]
    public int Parallel { get; set; } = 4;

    [Parameter]
    public ScriptBlock? HealthCheck { get; set; }

    [Parameter]
    public string Flake { get; set; } = ".";

    private readonly List<DotFleetNode> _nodes = new();
    private readonly List<DotBuildResult> _builds = new();

    protected override void ProcessRecord()
    {
        if (Node is { Length: > 0 })
        {
            _nodes.AddRange(Node);
        }

        if (BuildResult is { Length: > 0 })
        {
            _builds.AddRange(BuildResult);
            foreach (DotBuildResult build in BuildResult)
            {
                if (_nodes.All(node => node.Name != build.Node.Name))
                {
                    _nodes.Add(build.Node);
                }
            }
        }
    }

    protected override void EndProcessing()
    {
        IReadOnlyList<DotFleetNode> nodes = _nodes.Count > 0
            ? _nodes
            : CmdletServices.ResolveNodes(this, null, Flake);

        bool whatIf = CmdletServices.IsWhatIf(this);
        if (!whatIf && !ShouldProcess(string.Join(", ", nodes.Select(node => node.Name)), $"Deploy-DotFleet {Action}"))
        {
            return;
        }

        Func<DotFleetNode, bool>? health = null;
        if (HealthCheck is not null)
        {
            health = node =>
            {
                System.Collections.ObjectModel.Collection<PSObject> output = HealthCheck.Invoke(node);
                if (output.Count == 0)
                {
                    return true;
                }

                object? value = output[0].BaseObject;
                return value is not bool flag || flag;
            };
        }

        var options = new DeployOptions
        {
            Profiles = Profile,
            Action = Action,
            Canary = Canary,
            CanaryCount = CanaryCount,
            MagicRollback = MagicRollback,
            AutoRollback = AutoRollback,
            ConfirmTimeout = ConfirmTimeout,
            ActivationTimeout = ActivationTimeout,
            Parallel = Parallel,
            HealthCheck = health,
            WhatIf = CmdletServices.IsWhatIf(this),
        };

        foreach (DotDeployResult result in CmdletServices.Deploy().Deploy(nodes, _builds.Count > 0 ? _builds : null, options))
        {
            WriteObject(result);
            if (!result.Succeeded)
            {
                WriteError(new ErrorRecord(
                    new InvalidOperationException(result.Error),
                    "DotFleetDeployFailed",
                    ErrorCategory.InvalidResult,
                    result.Node));
            }
        }
    }
}

[Cmdlet(VerbsCommon.Undo, "DotFleetDeployment", SupportsShouldProcess = true)]
[OutputType(typeof(DotDeployResult))]
public sealed class UndoDotFleetDeploymentCommand : PSCmdlet
{
    [Parameter(Mandatory = true, ValueFromPipeline = true, ValueFromPipelineByPropertyName = true)]
    public DotFleetNode[] Node { get; set; } = Array.Empty<DotFleetNode>();

    [Parameter]
    public string Profile { get; set; } = "system";

    [Parameter]
    public int? Generation { get; set; }

    private readonly List<DotFleetNode> _nodes = new();

    protected override void ProcessRecord()
    {
        _nodes.AddRange(Node);
    }

    protected override void EndProcessing()
    {
        bool whatIf = CmdletServices.IsWhatIf(this);
        if (!whatIf && !ShouldProcess(string.Join(", ", _nodes.Select(node => node.Name)), "Undo-DotFleetDeployment"))
        {
            return;
        }

            foreach (DotDeployResult result in new UndoDeploymentService(CmdletServices.Ssh()).Undo(_nodes, Profile, Generation, CmdletServices.IsWhatIf(this)))
        {
            WriteObject(result);
        }
    }
}

[Cmdlet(VerbsLifecycle.Install, "DotFleetNode", SupportsShouldProcess = true, ConfirmImpact = ConfirmImpact.High)]
[OutputType(typeof(DotInstallResult))]
public sealed class InstallDotFleetNodeCommand : PSCmdlet
{
    [Parameter(ValueFromPipeline = true, ValueFromPipelineByPropertyName = true)]
    public DotFleetNode? Node { get; set; }

    [Parameter]
    public string? TargetHost { get; set; }

    [Parameter]
    public string Flake { get; set; } = ".";

    [Parameter]
    public string? FlakeAttr { get; set; }

    [Parameter]
    public int SshPort { get; set; } = 22;

    [Parameter]
    [ValidateSet("format,mount", "mount")]
    public string? DiskoMode { get; set; }

    [Parameter]
    public string? KexecUrl { get; set; }

    [Parameter]
    public string? ExtraFiles { get; set; }

    [Parameter]
    public string? GenerateHardwareConfig { get; set; }

    [Parameter]
    [ValidateSet("nixos-generate-config", "nixos-facter")]
    public string HardwareConfigMode { get; set; } = "nixos-generate-config";

    [Parameter]
    [ValidateSet("local", "remote", "auto")]
    public string BuildOn { get; set; } = "auto";

    [Parameter]
    public SwitchParameter NoReboot { get; set; }

    [Parameter]
    public SwitchParameter VmTest { get; set; }

    protected override void ProcessRecord()
    {
        string host = TargetHost ?? Node?.Hostname
            ?? throw new InvalidOperationException("Install-DotFleetNode requires -TargetHost or a node with Hostname.");

        bool whatIf = CmdletServices.IsWhatIf(this);
        if (!whatIf && !ShouldProcess(host, "Install NixOS (may wipe disks)"))
        {
            return;
        }

        var request = new InstallRequest
        {
            Node = Node,
            TargetHost = host,
            Flake = Node?.Flake ?? Flake,
            FlakeAttr = FlakeAttr,
            SshPort = Node?.SshPort ?? SshPort,
            DiskoMode = DiskoMode ?? Node?.Install?.DiskoMode ?? "format,mount",
            DiskoConfig = Node?.Install?.DiskoConfig,
            KexecUrl = KexecUrl ?? Node?.Install?.KexecUrl,
            ExtraFiles = ExtraFiles ?? Node?.Install?.ExtraFiles,
            GenerateHardwareConfig = GenerateHardwareConfig ?? Node?.Install?.HardwareConfigPath,
            HardwareConfigMode = HardwareConfigMode,
            BuildOn = BuildOn,
            NoReboot = NoReboot,
            VmTest = VmTest,
            WhatIf = CmdletServices.IsWhatIf(this),
            SshUser = Node?.SshUser ?? "root",
        };

        WriteObject(new InstallService(CmdletServices.Nix(), CmdletServices.Ssh()).Install(request));
    }
}
