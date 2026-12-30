# Agenda and capture

## Agenda

```powershell
Get-DotOrgAgenda
agenda -Days 7
agenda -Today
agenda -Overdue
agenda -TodoOnly -Tag work -Priority A
```

`Get-DotOrgAgenda` (alias `agenda`) scans `$DOTSHELL_ORG_DIR` or `-Path` and returns `OrgAgendaEntry` objects sorted as:

1. Overdue deadlines and scheduled items
2. Today's scheduled items and deadlines
3. Upcoming items inside the `-Days` window (default 7)
4. Unscheduled TODOs

Done headlines are omitted.

## Capture

```powershell
Add-DotOrgCapture -Template todo -Title 'Rebuild host' -Tag nix -Priority A -Scheduled 2026-12-31
capture -Template note -Title 'Idea' -Body 'Keep the parser pure.'
capture -Template journal -Title 'Standup'
capture -Template meeting -Title 'NixOS sync'
capture -Template link -Title 'Org manual' -Url 'https://orgmode.org'
```

Templates:

| Template | Target file | Result |
| --- | --- | --- |
| `todo` | `inbox.org` | `* TODO` headline with optional priority, tags, and planning |
| `note` | `inbox.org` | Plain headline with an inactive timestamp |
| `journal` | `journal.org` | Date heading plus a timed child entry |
| `meeting` | `inbox.org` | `* TODO Meeting:` headline scheduled for today |
| `link` | `inbox.org` | Headline containing an Org link |

`Add-DotOrgCapture` supports `-WhatIf`.

## TODO state and repeaters

```powershell
Set-DotOrgTodo -Path ~/org/inbox.org -Headline 'Rebuild host' -State DONE
org | Set-DotOrgTodo -State IN-PROGRESS
```

Moving a headline to a done keyword writes `CLOSED: [timestamp]`. When `SCHEDULED` or `DEADLINE` has a repeater, Dot Shell logs the state change, advances the timestamp, and resets the headline to the first TODO keyword:

| Repeater | Next occurrence |
| --- | --- |
| `+1w` | One interval after the original date |
| `.+1d` | One interval after today |
| `++1m` | Repeat until the date is after today |
