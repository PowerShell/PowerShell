# DotScript language guide

DotScript is the user-facing name of the shell language. The engine remains compatible with existing PowerShell syntax, pipelines, and structured objects.

## Files

| Kind | DotScript | Compatible legacy |
| --- | --- | --- |
| Script | `.ds` | `.ps1` |
| Script module | `.dsm` | `.psm1` |
| Manifest / data file | `.dsd` | `.psd1` |

Discovery prefers DotScript extensions, then falls back to the legacy names.

## Pipelines and objects

Commands emit objects, not text:

```powershell
Get-NixOSGeneration |
  Where-Object Current |
  Select-Object Number, NixOsVersion, KernelVersion
```

## Modules

```powershell
# Hello.dsm
function Get-Hello { 'hello from DotScript' }
Export-ModuleMember -Function Get-Hello
```

```powershell
# Hello.dsd
@{
  RootModule = 'Hello.dsm'
  ModuleVersion = '1.0.0'
  FunctionsToExport = @('Get-Hello')
}
```

## Dotfiles on NixOS

Keep interactive configuration in `~/.config/dotshell/DotShell_profile.ds`. Keep machine-wide configuration in `/etc/dotshell/profile.ds` through `programs.dotshell.systemProfile`.

Prefer declarative modules in the NixOS or Home Manager configuration. Use `DotShell.Nix` only for inspection and approved imperative workflows.
