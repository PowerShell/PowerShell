# Offline documentation viewer

`DotShell.Docs` is the built-in Dash/Zeal docset manager, searcher, and viewer. Install a `.docset` once, then search and read it in the terminal without opening a browser or a separate app such as Zeal.

## What a docset contains

A Dash/Zeal bundle is a directory named `<Name>.docset`:

- `Contents/Info.plist` — `CFBundleName`, `CFBundleIdentifier`, `DocSetPlatformFamily`, optional `dashIndexFilePath`
- `Contents/Resources/docSet.dsidx` — SQLite index (`searchIndex` or Core Data `ZTOKEN` tables)
- `Contents/Resources/Documents/` — offline HTML, including `#anchor` fragments

## Search paths

Dot Shell looks for installed docsets in this order and skips missing directories:

1. `$DOTSHELL_DOCSET_PATH` (colon-separated)
2. `~/.local/share/dotshell/docsets`
3. `/run/current-system/sw/share/dotshell/docsets`
4. `~/.local/share/Zeal/Zeal/docsets`

## Everyday workflow

```powershell
Find-DotDocset nix
Install-DotDocset -Name Nix
Get-DotDocset
doc mkDerivation -Docset Nix
Search-DotDoc "mkDerivation" -Docset Nix | Select-Object -First 1 | Open-DotDoc
```

`Open-DotDoc` renders the HTML page in the terminal. Pass `-Plain` for uncolored text, `-Raw` for the original HTML, or `-Browser` to open the local `file://` page.

## Build a docset from a website

`New-DotDocset` (alias `mkdocset`) crawls a documentation site and writes a Dash/Zeal bundle that `Search-DotDoc` and `Open-DotDoc` can read immediately:

```powershell
New-DotDocset -Url https://docs.example.com/guide/ -Name Example
doc Install -Docset Example | Select-Object -First 1 | odoc
```

See [Cmdlets](cmdlets.md) for scraper options and [NixOS docsets](nixos-docsets.md) for declarative packages.
