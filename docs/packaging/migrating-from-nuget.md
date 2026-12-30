# Migrating from NuGet and PowerShell Gallery

Dot Shell installs modules from Nix. The table below maps Gallery and NuGet workflows onto the packaging format.

| Previous workflow | Dot Shell replacement |
| --- | --- |
| PowerShell Gallery module | nixpkgs or overlay derivation built with `buildDotShellPackage` |
| `Install-Module` | `programs.dotshell.packages` or `dotshell.withPackages` |
| `Install-PSResource` | Same declarative Nix composition |
| `Find-Module` | `Find-DotPackage` / `nix search` for Nix attributes |
| NuGet package restore for runtime modules | Nix inputs and `flake.lock` |
| `.psd1` + `.psm1` module | `.dsd` + `.dsm`, with `.psd1` / `.psm1` still accepted |
| `.nupkg` layout | `$out/share/dotshell/Modules/<ModuleName>/` |
| `RequiredModules` in a manifest | `dotshellDependencies` on the derivation |
| Native helper on `PATH` | `runtimeDeps = [ pkgs.jq pkgs.curl ];` |
| `Save-Module` / private Gallery | Overlay flake, personal nixpkgs fork, or Hydra cache |
| Per-user `Install-Module -Scope CurrentUser` | Home Manager `programs.dotshell.packages` |
| Machine-wide Gallery install | NixOS `programs.dotshell.packages` |

## Convert a script module

1. Keep the module sources. Rename `.psd1` to `.dsd` and `.psm1` to `.dsm` when you want the DotScript names. Compatibility names still load.
2. Scaffold packaging files:

```powershell
New-DotPackage -Name MyModule -Path . -Kind Script
```

3. Point `src` at the module tree and run `Test-DotPackage`.
4. Build with `nix build` and compose with `programs.dotshell.packages`.

## Convert a binary cmdlet module

1. Keep the `.csproj` and cmdlet sources.
2. Reference `System.Management.Automation` from `$(DotShellSdkDir)` instead of a Gallery SDK package.
3. Set `kind = "binary"` and commit `deps.json` (`nugetDeps`).
4. Run `nix build .#package.fetch-deps` after dependency changes.

## Convert dependencies

Replace `RequiredModules = @('OtherModule')` with a Nix dependency:

```nix
buildDotShellPackage {
  pname = "my-module";
  dotshellDependencies = [ dotshellPackages.other-module ];
  runtimeDeps = [ pkgs.jq ];
}
```

`withPackages` and `programs.dotshell.packages` then load `other-module` automatically.

## Interactive installs

`Install-DotModule` still talks to a Nix profile for exploratory installs. Hardened hosts set `programs.dotshell.nixIntegration.allowImperativeInstall = false` and keep every module in the system or Home Manager configuration.

Gallery cmdlets such as `Install-Module` are outside the Dot Shell runtime. `Test-DotPackage` warns when a package tree still references Gallery or NuGet install commands.
