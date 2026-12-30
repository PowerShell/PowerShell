// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Nix.Models;
using DotShell.Nix.Packaging;

namespace DotShell.Nix.Services;

public sealed class DotPackageScaffoldService
{
    public DotPackageScaffoldResult Create(DotPackageScaffoldRequest request)
    {
        string moduleName = DotPackageNames.ToModuleName(request.Name);
        string pname = DotPackageNames.ToPname(request.Name);
        string packageRoot = Path.GetFullPath(Path.Combine(request.Path, moduleName));
        Directory.CreateDirectory(packageRoot);

        var files = new List<string>();
        string guid = Guid.NewGuid().ToString();
        string kind = DotPackageNames.KindLiteral(request.Kind);

        Write(packageRoot, $"{moduleName}.dsd", Manifest(moduleName, request, guid), files);

        if (request.Kind is DotPackageKind.Script or DotPackageKind.Hybrid)
        {
            Write(packageRoot, $"{moduleName}.dsm", ScriptModule(moduleName), files);
        }

        if (request.Kind is DotPackageKind.Binary or DotPackageKind.Hybrid)
        {
            Write(packageRoot, $"{moduleName}.csproj", ProjectFile(moduleName), files);
            Directory.CreateDirectory(Path.Combine(packageRoot, "Cmdlets"));
            Write(packageRoot, Path.Combine("Cmdlets", $"Get{moduleName}Command.cs"), CmdletSource(moduleName), files);
            Write(packageRoot, "deps.json", "[]\n", files);
        }

        Write(packageRoot, "package.nix", PackageNix(pname, moduleName, request, kind), files);
        Write(packageRoot, "flake.nix", FlakeNix(pname), files);
        Directory.CreateDirectory(Path.Combine(packageRoot, "Tests"));
        Write(packageRoot, Path.Combine("Tests", $"{moduleName}.Tests.ps1"), PesterTest(moduleName, request.Kind), files);

        return new DotPackageScaffoldResult
        {
            Name = moduleName,
            Path = packageRoot,
            Kind = request.Kind,
            Version = request.Version,
            Files = files,
        };
    }

    private static void Write(string root, string relativePath, string contents, List<string> files)
    {
        string fullPath = Path.Combine(root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        File.WriteAllText(fullPath, contents);
        files.Add(fullPath);
    }

    private static string Manifest(string moduleName, DotPackageScaffoldRequest request, string guid)
    {
        string rootModule = request.Kind == DotPackageKind.Binary ? $"{moduleName}.dll" : $"{moduleName}.dsm";
        string functions = request.Kind == DotPackageKind.Binary ? "@()" : $"@('Get-{moduleName}')";
        string cmdlets = request.Kind == DotPackageKind.Script ? "@()" : $"@('Get-{moduleName}')";

        return
            "@{\n" +
            $"    RootModule = '{rootModule}'\n" +
            $"    ModuleVersion = '{request.Version}'\n" +
            $"    GUID = '{guid}'\n" +
            $"    Author = '{Escape(request.Author)}'\n" +
            "    CompanyName = 'Dot Shell'\n" +
            $"    Description = '{Escape(request.Description)}'\n" +
            "    CompatibleDotShellVersion = '1.0'\n" +
            "    PowerShellVersion = '7.0'\n" +
            "    CompatiblePSEditions = @('Core')\n" +
            $"    FunctionsToExport = {functions}\n" +
            $"    CmdletsToExport = {cmdlets}\n" +
            "    AliasesToExport = @()\n" +
            "    PrivateData = @{\n" +
            "        DotShell = @{\n" +
            "            RuntimeDeps = @()\n" +
            "            RequiredDotShellModules = @()\n" +
            "        }\n" +
            "    }\n" +
            "}\n";
    }

    private static string ScriptModule(string moduleName)
    {
        return
            $"function Get-{moduleName} {{\n" +
            "    [CmdletBinding()]\n" +
            "    param(\n" +
            "        [string] $Name = 'Dot Shell'\n" +
            "    )\n\n" +
            $"    \"Hello, $Name, from {moduleName}.\"\n" +
            "}\n\n" +
            $"Export-ModuleMember -Function Get-{moduleName}\n";
    }

    private static string ProjectFile(string moduleName)
    {
        return
            "<Project Sdk=\"Microsoft.NET.Sdk\">\n" +
            "  <PropertyGroup>\n" +
            "    <TargetFramework>net11.0</TargetFramework>\n" +
            "    <Nullable>enable</Nullable>\n" +
            "    <ImplicitUsings>enable</ImplicitUsings>\n" +
            $"    <AssemblyName>{moduleName}</AssemblyName>\n" +
            $"    <RootNamespace>{moduleName}</RootNamespace>\n" +
            "  </PropertyGroup>\n" +
            "  <ItemGroup>\n" +
            "    <Reference Include=\"System.Management.Automation\">\n" +
            "      <HintPath>$(DotShellSdkDir)/System.Management.Automation.dll</HintPath>\n" +
            "      <Private>false</Private>\n" +
            "    </Reference>\n" +
            "  </ItemGroup>\n" +
            "</Project>\n";
    }

    private static string CmdletSource(string moduleName)
    {
        return
            "using System.Management.Automation;\n\n" +
            $"namespace {moduleName};\n\n" +
            $"[Cmdlet(VerbsCommon.Get, \"{moduleName}\")]\n" +
            "[OutputType(typeof(string))]\n" +
            $"public sealed class Get{moduleName}Command : PSCmdlet\n" +
            "{\n" +
            "    [Parameter(Position = 0)]\n" +
            "    public string Name { get; set; } = \"Dot Shell\";\n\n" +
            "    protected override void ProcessRecord()\n" +
            "    {\n" +
            $"        WriteObject($\"Hello, {{Name}}, from {moduleName}.\");\n" +
            "    }\n" +
            "}\n";
    }

    private static string PackageNix(string pname, string moduleName, DotPackageScaffoldRequest request, string kind)
    {
        string extra = request.Kind == DotPackageKind.Script
            ? string.Empty
            : $"  projectFile = \"{moduleName}.csproj\";\n  nugetDeps = ./deps.json;\n";

        return
            "{ lib, buildDotShellPackage }:\n\n" +
            "buildDotShellPackage {\n" +
            $"  pname = \"{pname}\";\n" +
            $"  moduleName = \"{moduleName}\";\n" +
            $"  version = \"{request.Version}\";\n" +
            "  src = ./.;\n" +
            $"  kind = \"{kind}\";\n" +
            extra +
            $"  description = \"{Escape(request.Description)}\";\n" +
            $"  license = \"{Escape(request.License)}\";\n\n" +
            "  meta = {\n" +
            $"    description = \"{Escape(request.Description)}\";\n" +
            "    license = lib.licenses.mit;\n" +
            "    platforms = lib.platforms.linux;\n" +
            "  };\n" +
            "}\n";
    }

    private static string FlakeNix(string pname)
    {
        return
            "{\n" +
            $"  description = \"Dot Shell package {pname}\";\n\n" +
            "  inputs.nixpkgs.url = \"github:NixOS/nixpkgs/nixos-unstable\";\n" +
            "  inputs.dotshell.url = \"github:joseph-redmond/PowerShell\";\n\n" +
            "  outputs = { self, nixpkgs, dotshell }:\n" +
            "    let\n" +
            "      systems = [ \"x86_64-linux\" \"aarch64-linux\" ];\n" +
            "      forAllSystems = nixpkgs.lib.genAttrs systems;\n" +
            "    in\n" +
            "    {\n" +
            "      packages = forAllSystems (system:\n" +
            "        let\n" +
            "          pkgs = import nixpkgs {\n" +
            "            inherit system;\n" +
            "            overlays = [ dotshell.overlays.default ];\n" +
            "          };\n" +
            "        in\n" +
            "        {\n" +
            "          default = pkgs.callPackage ./package.nix { };\n" +
            "        });\n" +
            "    };\n" +
            "}\n";
    }

    private static string PesterTest(string moduleName, DotPackageKind kind)
    {
        string assertion = kind == DotPackageKind.Binary
            ? $"        Get-Command Get-{moduleName} | Should -Not -BeNullOrEmpty"
            : $"        Get-{moduleName} -Name 'NixOS' | Should -Match 'NixOS'";

        return
            $"Describe '{moduleName}' {{\n" +
            "    It 'loads the scaffolded module' {\n" +
            $"        Import-Module \"$PSScriptRoot/../{moduleName}.dsd\" -Force\n" +
            assertion + "\n" +
            "    }\n" +
            "}\n";
    }

    private static string Escape(string value) => value.Replace("'", "''", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);
}
