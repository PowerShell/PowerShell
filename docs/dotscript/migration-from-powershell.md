# Migration from PowerShell

## What changed

| Area | PowerShell | Dot Shell |
| --- | --- | --- |
| Binary | `pwsh` | `dotsh` |
| Language name | PowerShell | DotScript |
| Scripts | `.ps1` | `.ds` (`.ps1` still works) |
| Modules | `.psm1` / `.psd1` | `.dsm` / `.dsd` (legacy still works) |
| Config | `~/.config/powershell` | `~/.config/dotshell` |
| System profile | `$PSHOME/profile.ps1` | `/etc/dotshell/profile.ds` |
| Package manager | PSGallery / NuGet | NixOS modules and `DotShell.Nix` |
| Telemetry | Optional / default-on historically | Removed; `CanSendTelemetry` is always false |

## Compatibility

- Internal .NET namespaces such as `System.Management.Automation` are unchanged
- Existing `.ps1`, `.psm1`, and `.psd1` files continue to load
- Pester tests and binary modules that target the SMA API continue to work
- `PSModulePath` remains populated and is merged with `DOTSHELL_MODULE_PATH`

## Removed runtime modules

`PowerShellGet`, `PackageManagement`, and `Microsoft.PowerShell.PSResourceGet` are no longer bundled. Install software through NixOS, Home Manager, or `Install-DotModule`.

`PSReadLine`, `Microsoft.PowerShell.Archive`, and `Microsoft.PowerShell.ThreadJob` remain available.
