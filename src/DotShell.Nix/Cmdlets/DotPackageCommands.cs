// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Management.Automation;
using DotShell.Nix.Models;
using DotShell.Nix.Services;

namespace DotShell.Nix.Cmdlets;

[Cmdlet(VerbsCommon.New, "DotPackage", SupportsShouldProcess = true)]
[OutputType(typeof(DotPackageScaffoldResult))]
public sealed class NewDotPackageCommand : PSCmdlet
{
    [Parameter(Mandatory = true, Position = 0)]
    public string Name { get; set; } = string.Empty;

    [Parameter(Position = 1)]
    public string Path { get; set; } = ".";

    [Parameter]
    [ValidateSet("Script", "Binary", "Hybrid")]
    public string Kind { get; set; } = "Script";

    [Parameter]
    public string Version { get; set; } = "0.1.0";

    [Parameter]
    public string Author { get; set; } = "Dot Shell";

    [Parameter]
    public string License { get; set; } = "MIT";

    [Parameter]
    public string Description { get; set; } = "Dot Shell package";

    protected override void ProcessRecord()
    {
        string target = SessionState.Path.GetUnresolvedProviderPathFromPSPath(Path);
        if (!ShouldProcess(target, $"Scaffold Dot Shell package {Name}"))
        {
            return;
        }

        var request = new DotPackageScaffoldRequest
        {
            Name = Name,
            Path = target,
            Kind = Enum.Parse<DotPackageKind>(Kind, ignoreCase: true),
            Version = Version,
            Author = Author,
            License = License,
            Description = Description,
        };

        WriteObject(new DotPackageScaffoldService().Create(request));
    }
}

[Cmdlet(VerbsDiagnostic.Test, "DotPackage")]
[OutputType(typeof(DotPackageValidationResult))]
public sealed class TestDotPackageCommand : PSCmdlet
{
    [Parameter(Mandatory = true, Position = 0, ValueFromPipeline = true, ValueFromPipelineByPropertyName = true)]
    [Alias("FullName")]
    public string Path { get; set; } = ".";

    protected override void ProcessRecord()
    {
        string target = SessionState.Path.GetUnresolvedProviderPathFromPSPath(Path);
        WriteObject(new DotPackageValidationService().Validate(target));
    }
}

[Cmdlet(VerbsCommon.Get, "DotPackage")]
[OutputType(typeof(DotPackageInfo))]
public sealed class GetDotPackageCommand : PSCmdlet
{
    [Parameter]
    public string[]? ModulePath { get; set; }

    protected override void ProcessRecord()
    {
        IEnumerable<string>? roots = ModulePath;
        foreach (DotPackageInfo package in new DotPackageDiscoveryService().List(roots))
        {
            WriteObject(package);
        }
    }
}
