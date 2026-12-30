// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Management.Automation;
using System.Text.Json;
using System.Management.Automation.Runspaces;
using System.Runtime.CompilerServices;
using DotShell.Nix.Runtime;
using DotShell.Nix.Services;

namespace DotShell.Nix.Cmdlets;

internal static class CmdletServices
{
    private static readonly ConditionalWeakTable<Runspace, DotEnvironmentStack> s_environments = new();

    internal static DotEnvironmentStack Environments =>
        s_environments.GetValue(Runspace.DefaultRunspace ?? throw new InvalidOperationException("No active runspace."), _ => new());

    internal static string DefaultFlake => Environment.GetEnvironmentVariable("DOTSHELL_DEFAULT_FLAKE") ?? ".";

    internal static NixCli Cli() => new(NixRuntime.Runner);

    internal static INixOsGenerationStore GenerationStore { get; set; } = new FileSystemNixOsGenerationStore();

    internal static PSObject ToPsObject(object value)
    {
        return new PSObject(value);
    }

    internal static object JsonToObject(JsonDocument document)
    {
        return ConvertJson(document.RootElement);
    }

    private static object ConvertJson(JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                var result = new PSObject();
                foreach (JsonProperty property in value.EnumerateObject())
                {
                    result.Properties.Add(new PSNoteProperty(property.Name, ConvertJson(property.Value)));
                }
                return result;
            case JsonValueKind.Array:
                return value.EnumerateArray().Select(ConvertJson).ToArray();
            case JsonValueKind.String: return value.GetString()!;
            case JsonValueKind.Number: return value.TryGetInt64(out long number) ? number : value.GetDouble();
            case JsonValueKind.True: return true;
            case JsonValueKind.False: return false;
            default: return null!;
        }
    }
}

[Cmdlet(VerbsCommon.Find, "DotPackage")]
[Alias("Search-NixPackage")]
[OutputType(typeof(NixPackageInfo))]
public sealed class FindDotPackageCommand : PSCmdlet
{
    [Parameter(Mandatory = true, Position = 0)]
    public string Query { get; set; } = string.Empty;

    [Parameter]
    public string Flake { get; set; } = "nixpkgs";

    protected override void ProcessRecord()
    {
        var service = new NixPackageService(CmdletServices.Cli());
        foreach (NixPackageInfo package in service.Find(Query, Flake))
        {
            WriteObject(package);
        }
    }
}

[Cmdlet(VerbsLifecycle.Install, "DotModule", SupportsShouldProcess = true)]
[OutputType(typeof(NixProfileElement))]
public sealed class InstallDotModuleCommand : PSCmdlet
{
    [Parameter(Mandatory = true, Position = 0)]
    public string Name { get; set; } = string.Empty;

    protected override void ProcessRecord()
    {
        try
        {
            if (!ShouldProcess(Name, "Install Dot Shell module")) { return; }
            var service = new NixProfileService(CmdletServices.Cli());
            WriteObject(service.Install(Name));
        }
        catch (Exception ex)
        {
            ThrowTerminatingError(new ErrorRecord(ex, "InstallDotModuleFailed", ErrorCategory.InvalidOperation, Name));
        }
    }
}

[Cmdlet(VerbsLifecycle.Uninstall, "DotModule", SupportsShouldProcess = true)]
public sealed class UninstallDotModuleCommand : PSCmdlet
{
    [Parameter(Mandatory = true, Position = 0)]
    public string Name { get; set; } = string.Empty;

    protected override void ProcessRecord()
    {
        try
        {
            if (!ShouldProcess(Name, "Uninstall Dot Shell module")) { return; }
            new NixProfileService(CmdletServices.Cli()).Uninstall(Name);
        }
        catch (Exception ex)
        {
            WriteError(new ErrorRecord(ex, "UninstallDotModuleFailed", ErrorCategory.InvalidOperation, Name));
        }
    }
}

[Cmdlet(VerbsCommon.Get, "DotModule")]
[OutputType(typeof(NixProfileElement))]
public sealed class GetDotModuleCommand : PSCmdlet
{
    protected override void ProcessRecord()
    {
        foreach (NixProfileElement element in new NixProfileService(CmdletServices.Cli()).List())
        {
            WriteObject(element);
        }
    }
}

[Cmdlet(VerbsData.Update, "DotLock", SupportsShouldProcess = true)]
public sealed class UpdateDotLockCommand : PSCmdlet
{
    [Parameter(Position = 0)]
    public string Flake { get; set; } = CmdletServices.DefaultFlake;

    protected override void ProcessRecord()
    {
        if (!ShouldProcess(Flake, "Update flake.lock")) { return; }
        new NixFlakeService(CmdletServices.Cli()).UpdateLock(Flake);
        WriteObject($"Updated flake.lock for {Flake}");
    }
}

[Cmdlet(VerbsCommon.Enter, "DotEnv")]
[Alias("Use-NixShell")]
public sealed class EnterDotEnvCommand : PSCmdlet
{
    [Parameter(Position = 0)]
    public string Flake { get; set; } = CmdletServices.DefaultFlake;

    protected override void ProcessRecord()
    {
        IReadOnlyDictionary<string, string> variables = new NixDevEnvService(CmdletServices.Cli()).GetEnvironment(Flake);
        CmdletServices.Environments.Enter(variables);
        WriteObject(variables);
    }
}

[Cmdlet("Exit", "DotEnv")]
public sealed class ExitDotEnvCommand : PSCmdlet
{
    protected override void ProcessRecord()
    {
        if (!CmdletServices.Environments.Exit())
        {
            WriteError(new ErrorRecord(new InvalidOperationException("No Dot Shell environment to exit."),
                "NoDotEnvironment", ErrorCategory.InvalidOperation, null));
        }
    }
}

[Cmdlet(VerbsCommon.Get, "NixStoreInfo")]
public sealed class GetNixStoreInfoCommand : PSCmdlet
{
    [Parameter(Mandatory = true, Position = 0)]
    public string Path { get; set; } = string.Empty;

    protected override void ProcessRecord()
    {
        using JsonDocument document = new NixFlakeService(CmdletServices.Cli()).GetStoreInfo(Path);
        WriteObject(CmdletServices.JsonToObject(document));
    }
}

[Cmdlet(VerbsLifecycle.Invoke, "NixEval")]
public sealed class InvokeNixEvalCommand : PSCmdlet
{
    [Parameter(Mandatory = true, Position = 0)]
    public string Expression { get; set; } = string.Empty;

    [Parameter]
    public string? Flake { get; set; }

    protected override void ProcessRecord()
    {
        using JsonDocument document = new NixFlakeService(CmdletServices.Cli()).Eval(Expression, Flake);
        WriteObject(CmdletServices.JsonToObject(document));
    }
}

[Cmdlet(VerbsDiagnostic.Test, "NixFlake")]
public sealed class TestNixFlakeCommand : PSCmdlet
{
    [Parameter(Position = 0)]
    public string Flake { get; set; } = CmdletServices.DefaultFlake;

    protected override void ProcessRecord()
    {
        try
        {
            using JsonDocument document = new NixFlakeService(CmdletServices.Cli()).GetMetadata(Flake);
            WriteObject(CmdletServices.JsonToObject(document));
        }
        catch (Exception ex)
        {
            WriteError(new ErrorRecord(ex, "TestNixFlakeFailed", ErrorCategory.InvalidResult, Flake));
            WriteObject(false);
        }
    }
}

[Cmdlet(VerbsCommon.Get, "NixOSGeneration")]
[OutputType(typeof(NixOsGeneration))]
public sealed class GetNixOSGenerationCommand : PSCmdlet
{
    protected override void ProcessRecord()
    {
        foreach (NixOsGeneration generation in CmdletServices.GenerationStore.List())
        {
            WriteObject(generation);
        }
    }
}

[Cmdlet(VerbsLifecycle.Invoke, "NixOSRebuild", SupportsShouldProcess = true)]
[OutputType(typeof(NixOsRebuildResult))]
public sealed class InvokeNixOSRebuildCommand : PSCmdlet
{
    [Parameter(Position = 0)]
    [ValidateSet("switch", "boot", "test", "build", "dry-build")]
    public string Action { get; set; } = "dry-build";

    [Parameter]
    public string? Flake { get; set; }

    [Parameter]
    public string? TargetHost { get; set; }

    [Parameter]
    public string? BuildHost { get; set; }

    protected override void ProcessRecord()
    {
        if (!ShouldProcess($"NixOS host", $"nixos-rebuild {Action}"))
        {
            return;
        }

        NixOsRebuildResult result = new NixOsRebuildService(CmdletServices.Cli())
            .Rebuild(Action, Flake, TargetHost, BuildHost);
        WriteObject(result);
        if (!result.Succeeded)
        {
            WriteError(new ErrorRecord(
                new InvalidOperationException(result.Error),
                "NixOSRebuildFailed",
                ErrorCategory.InvalidResult,
                Action));
        }
    }
}

[Cmdlet(VerbsCommon.Get, "NixOSOption")]
[OutputType(typeof(NixOsOptionInfo))]
public sealed class GetNixOSOptionCommand : PSCmdlet
{
    [Parameter(Mandatory = true, Position = 0)]
    public string Option { get; set; } = string.Empty;

    [Parameter]
    public string? Flake { get; set; }

    [Parameter]
    public string? Configuration { get; set; }

    protected override void ProcessRecord()
    {
        WriteObject(new NixOsOptionService(CmdletServices.Cli()).Get(Option, Flake, Configuration));
    }
}

[Cmdlet(VerbsCommon.Clear, "NixOSGeneration", SupportsShouldProcess = true, ConfirmImpact = ConfirmImpact.High)]
[OutputType(typeof(NixMaintenanceResult))]
public sealed class ClearNixOSGenerationCommand : PSCmdlet
{
    [Parameter]
    public string? OlderThan { get; set; }

    [Parameter]
    public SwitchParameter DeleteOld { get; set; }

    protected override void ProcessRecord()
    {
        if (!ShouldProcess("NixOS generations", "nix-collect-garbage"))
        {
            return;
        }

        NixMaintenanceResult result = new NixStoreMaintenanceService(CmdletServices.Cli())
            .CollectGarbage(olderThan: OlderThan, deleteOldSystemGenerations: DeleteOld);
        WriteObject(result);
    }
}

[Cmdlet(VerbsCommon.Optimize, "NixStore", SupportsShouldProcess = true)]
[OutputType(typeof(NixMaintenanceResult))]
public sealed class OptimizeNixStoreCommand : PSCmdlet
{
    protected override void ProcessRecord()
    {
        if (!ShouldProcess("Nix store", "nix store optimise"))
        {
            return;
        }

        WriteObject(new NixStoreMaintenanceService(CmdletServices.Cli()).Optimise());
    }
}
