# Org-mode

Dot Shell ships a built-in Org-mode implementation in the `DotShell.Org` module. You can keep notes, TODOs, agendas, clocks, Babel blocks, and tangled dotfiles in ordinary `.org` files without installing Emacs.

The default Org directory is `$DOTSHELL_ORG_DIR`, which falls back to `~/org`. Capture writes to `$DOTSHELL_ORG_INBOX` or `inbox.org` in that directory.

## Parse and filter headlines

```powershell
Get-DotOrgNode
org -Todo TODO -Tag nix -Priority A
org -Scheduled -Deadline -Search parser
org ~/org/inbox.org -Property ID=parser-1
```

`Get-DotOrgNode` (alias `org`) emits `OrgNode` objects with level, TODO state, priority, tags (including inherited tags), planning timestamps, properties, logbook clocks, lists, tables, links, and Babel blocks.

Supported headline syntax includes:

- File keywords such as `#+TITLE:`, `#+AUTHOR:`, `#+TODO:`, `#+FILETAGS:`, and `#+PROPERTY:`
- TODO sequences, `[#A]` priorities, and `:work:nix:` tags
- `SCHEDULED`, `DEADLINE`, and `CLOSED` planning lines with active and inactive timestamps, ranges, and repeaters (`+1w`, `.+1d`, `++1m`)
- `:PROPERTIES:` and `:LOGBOOK:` drawers
- Checkboxes, statistics cookies, tables, `[[links]]`, and `#+BEGIN_SRC` blocks

## Clocking

```powershell
Start-DotOrgClock -Path ~/org/inbox.org -Headline 'Write docs'
Stop-DotOrgClock -Path ~/org/inbox.org
Get-DotOrgClockReport -GroupBy tag -Since (Get-Date).AddDays(-7)
```

Clocks are stored as `CLOCK:` lines in a `:LOGBOOK:` drawer.

## Tables

```powershell
ConvertFrom-DotOrgTable -Path ~/org/inventory.org | Sort-Object Name
@'
| Name | Lang |
|------+------|
| dotsh | nix |
'@ | ConvertFrom-DotOrgTable
```

See [agenda and capture](agenda-and-capture.md), [Babel and tangling](babel-and-tangling.md), and [export and the editor](export-and-editor.md).
