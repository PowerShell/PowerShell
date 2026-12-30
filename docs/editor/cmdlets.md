# Editor cmdlets

`DotShell.Edit` is a built-in module. Cmdlets emit structured objects that stay in the pipeline.

## Edit-DotFile

Aliases: `edit`, `ed`

```powershell
Edit-DotFile [-Path <string[]>] [-Line <int>] [-Diff] [-ReadOnly] [-NoTree] [-Editor <string>]
```

Accepts pipeline input by value (`string`, `FileSystemInfo`) and by property name (`FullName`, `Path`, `LineNumber`).

The launcher prefers `dotshell-editor`, then `$env:DOTSHELL_EDITOR`, `$env:EDITOR`, `nvim`, and `vi`.

```powershell
Search-DotText 'programs.dotshell' | Edit-DotFile
Get-ChildItem *.nix | Edit-DotFile -ReadOnly
edit ./left.nix ./right.nix -Diff
```

## Format-DotFile

```powershell
Format-DotFile [-Path <string[]>] [-Check] [-Formatter <string>] [-WhatIf]
```

| Extension | Formatter |
| --- | --- |
| `.nix` | `nixfmt` |
| `.sh`, `.bash` | `shfmt` |
| `.lua` | `stylua` |
| `.json`, `.yaml`, `.yml`, `.md`, `.ts`, `.js` | `prettier` if installed |
| `.scala` | `scalafmt` if installed |

The cmdlet emits `DotFormatResult` objects with `Path`, `Formatter`, `Changed`, `Success`, and `Error`.

```powershell
Get-ChildItem -Recurse *.nix | Format-DotFile
Format-DotFile ./flake.nix -Check
```

## Find-DotFile

Alias: `ff`

```powershell
Find-DotFile [-Path <string>] [-Pattern <string>] [-Extension <string[]>] [-Hidden]
```

Uses `fd` when it is installed and falls back to .NET directory enumeration. Results are `DotFileMatch` objects with `Path`, `FullName`, and `Name`.

```powershell
ff -Extension nix | Format-DotFile
```

## Search-DotText

Alias: `fg`

```powershell
Search-DotText -Pattern <string> [-Path <string>] [-Glob <string[]>] [-CaseSensitive]
```

Wraps `rg --json` and emits `DotTextMatch` objects with `Path`, `LineNumber`, `Column`, `LineText`, and `MatchText`. Piping into `Edit-DotFile` opens the file at `LineNumber`.
