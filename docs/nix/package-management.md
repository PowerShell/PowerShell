# Package and module management

Dot Shell uses two tiers on NixOS.

## Tier 1: declarative modules

Package a DotScript module with `buildDotShellPackage` or the compatible `lib.mkDotScriptModule` wrapper. The full packaging contract lives in [Dot Shell packaging](../packaging/index.md).

```nix
dotshell.lib.mkDotScriptModule {
  name = "MyDotfiles";
  src = ./modules/MyDotfiles;
}
```

The helper installs files to `$out/share/dotshell/Modules/<Name>/`. NixOS links those paths into `/run/current-system/sw/share/dotshell/Modules`.

Lock files stay explicit. Read and install commands pass `--no-update-lock-file`. Run `Update-DotLock` only when you intend to change `flake.lock`. Binary caches such as `cache.nixos.org` remain the source of built artifacts.

## Tier 2: interactive `DotShell.Nix`

| Cmdlet | Purpose |
| --- | --- |
| `Find-DotPackage` / `Search-NixPackage` | `nix search --json` |
| `Install-DotModule` | `nix profile install` into `~/.local/share/dotshell/profile` |
| `Uninstall-DotModule` | Remove from the user profile |
| `Get-DotModule` | List the user profile |
| `Update-DotLock` | `nix flake update` |
| `Enter-DotEnv` / `Use-NixShell` | Merge `nix print-dev-env --json` into the session |
| `Get-NixStoreInfo` | `nix path-info --json` |
| `Invoke-NixEval` | `nix eval --json` |
| `Test-NixFlake` | `nix flake metadata --json` |
| `Get-NixOSGeneration` | List `/nix/var/nix/profiles/system` generations |
| `Invoke-NixOSRebuild` | Typed `nixos-rebuild` wrapper |
| `Get-NixOSOption` | `nixos-option` or flake `nixosConfigurations` eval |
| `Clear-NixOSGeneration` | `nix-collect-garbage` with `-WhatIf` |
| `Optimize-NixStore` | `nix store optimise` with `-WhatIf` |
| `New-DotPackage` | Scaffold a nixpkgs-compliant Dot Shell package |
| `Test-DotPackage` | Validate a package tree or Nix store output |
| `Get-DotPackage` | List installed Dot Shell packages from module paths |

```powershell
Find-DotPackage hello
Get-NixOSGeneration | Format-Table Number, Current, NixOsVersion
Invoke-NixOSRebuild -Action dry-build -Flake '.#host'
Get-NixOSOption -Option programs.dotshell.enable
```

`Enter-DotEnv .` imports exported Nix development environment variables into the current session. `Exit-DotEnv` restores the previous values. Entries can be nested. Shell hooks are not executed.

`Install-DotModule` refuses to mutate the user profile when `DOTSHELL_ALLOW_IMPERATIVE_INSTALL=0`.
