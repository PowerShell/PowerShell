# Documentation cmdlets

All `DotShell.Docs` cmdlets emit structured DotScript objects.

## Manage installed docsets

| Cmdlet | Purpose |
| --- | --- |
| `Get-DotDocset` | List installed docsets (`Name`, `Identifier`, `Family`, `Path`, `EntryCount`, `Source`) |
| `Find-DotDocset` | Search the Dash/Zeal catalog or a custom `-FeedUrl` |
| `Install-DotDocset` | Download or copy a `.tgz` / `.tar.gz` / `.zip` / local `.docset` into the user store |
| `Uninstall-DotDocset` | Remove a user-installed docset |

```powershell
Get-DotDocset
Find-DotDocset -Query python
Install-DotDocset -LocalPath ./Nix.docset
Install-DotDocset -ArchiveUrl https://example.com/Nix.tgz -Name Nix
Uninstall-DotDocset -Name Nix
```

Imperative install and uninstall refuse to run when `DOTSHELL_ALLOW_IMPERATIVE_INSTALL=0`. Declare docsets with `programs.dotshell.docs.docsets` instead. `Uninstall-DotDocset` also refuses to delete read-only Nix store docsets.

## Search and open

| Cmdlet | Aliases | Purpose |
| --- | --- | --- |
| `Search-DotDoc` | `doc`, `sdoc` | Search `docSet.dsidx` across installed docsets |
| `Open-DotDoc` | `odoc` | Render a hit in the terminal or open it with `-Browser` |

```powershell
doc mkDerivation -Docset Nix -Limit 10
Search-DotDoc "mkDerivation" -Docset Nix | Select-Object -First 1 | Open-DotDoc
Open-DotDoc -Query mkDerivation -Docset Nix -Plain
Open-DotDoc -Query mkDerivation -Docset Nix -Browser
```

Search is case-insensitive and ranks exact matches, then prefixes, then substrings.

## Scrape a documentation website

`New-DotDocset` (alias `mkdocset`) turns a docs site into a `.docset` bundle.

| Parameter | Default | Meaning |
| --- | --- | --- |
| `-Url` | required | Starting page |
| `-Name` | required | Display name; also seeds identifier and platform family |
| `-OutputPath` | user docset store | Directory that receives `<Name>.docset` |
| `-MaxDepth` | `3` | Crawl depth from the start URL |
| `-MaxPages` | `500` | Page cap |
| `-IncludePattern` / `-ExcludePattern` | none | Optional URL regex filters |
| `-Concurrency` | `4` | Parallel fetches |
| `-DelayMs` | `100` | Polite delay between requests |
| `-IgnoreRobotsTxt` | off | Skip `robots.txt` `Disallow` rules |
| `-IncludeAssets` | off | Save same-origin CSS and images |
| `-Force` | off | Overwrite an existing bundle |

By default the crawler stays on the starting URL's origin and path prefix.

```powershell
# Scrape into the user store so Search-DotDoc works immediately
New-DotDocset -Url https://docs.example.com/guide/ -Name Example

# Keep the crawl on install pages and skip the blog
New-DotDocset -Url https://docs.example.com/guide/ -Name Example `
  -IncludePattern 'install' -ExcludePattern 'blog' -Force

# Write a bundle for declarative Nix packaging
New-DotDocset -Url https://docs.example.com/guide/ -Name Example -OutputPath ./docsets
```

When `DOTSHELL_ALLOW_IMPERATIVE_INSTALL=0`, writing to the default user store is refused. Pass `-OutputPath` to generate a bundle for `lib.mkDotDocset`.
