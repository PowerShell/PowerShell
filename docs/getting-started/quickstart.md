# Quickstart

## First session

```sh
dotsh
```

The banner and prompt identify Dot Shell:

```text
Dot Shell <commit>
DS ~>
```

`--version` prints `Dot Shell <commit>`. `--help` describes `dotsh` and DotScript.

## Profiles

Dot Shell loads profiles in this order:

1. `/etc/dotshell/profile.ds`
2. `/etc/dotshell/DotShell_profile.ds`
3. `~/.config/dotshell/profile.ds`
4. `~/.config/dotshell/DotShell_profile.ds`

If a `.ds` profile is missing, the matching legacy `.ps1` profile is used.

## Run a DotScript file

```sh
dotsh -File ./hello.ds
```

```powershell
# hello.ds
Get-ChildItem ~/.config/dotshell
```

Legacy `.ps1` files still run.

## Import a module

Place a module in a discovered module path, then:

```powershell
Import-Module DotShell.Nix
Find-DotPackage hello
Import-Module DotShell.Deploy
Get-DotFleetNode -Flake .
Import-Module DotShell.Docs
doc mkDerivation
```

## Edit a file

```powershell
edit ./flake.nix
Find-DotFile -Extension nix | Format-DotFile
```

See [the bundled editor](../editor/overview.md).

## Capture an Org TODO

```powershell
capture -Template todo -Title 'Rebuild host' -Tag nix
agenda -Today
```

See [Org-mode](../org/index.md).
