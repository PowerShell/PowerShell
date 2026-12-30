# Export and editor

## Export

```powershell
Export-DotOrg -Path ~/org/notes.org -Format Markdown
org-export -Format Html -OutputPath /tmp/notes.html
org-export -Format Json
org-export -Format Ics -OutputPath ~/org/agenda.ics
```

`Export-DotOrg` (alias `org-export`) is a pure .NET exporter:

| Format | Output |
| --- | --- |
| `Markdown` | Headlines, planning lines, links, and fenced source blocks |
| `Html` | A self-contained document with simple readable styling |
| `Json` | Structured keywords and headlines |
| `Ics` | RFC 5545 `VCALENDAR` with `VEVENT` entries for `SCHEDULED` / `DEADLINE` and `VTODO` entries for TODO headlines |

## Bundled editor

`dotshell-editor` loads `nvim-orgmode` when the plugin is available in nixpkgs (`vimPlugins.orgmode`). Opening a `.org` file enables Org folding, TODO cycling, agenda, and capture.

| Key | Action |
| --- | --- |
| `<leader>oa` | Org agenda |
| `<leader>oc` | Org capture |

Agenda files come from `$DOTSHELL_ORG_DIR` (`~/org` by default). Capture uses `$DOTSHELL_ORG_INBOX`.

## NixOS and Home Manager

```nix
programs.dotshell = {
  enable = true;
  org = {
    enable = true;
    directory = "~/org";
    defaultNotesFile = "$DOTSHELL_ORG_DIR/inbox.org";
    todoKeywords = "TODO IN-PROGRESS WAITING | DONE CANCELED";
  };
};
```

| Option | Default | Environment |
| --- | --- | --- |
| `org.enable` | `true` | Enables the variables below |
| `org.directory` | `~/org` | `DOTSHELL_ORG_DIR` |
| `org.defaultNotesFile` | `$DOTSHELL_ORG_DIR/inbox.org` | `DOTSHELL_ORG_INBOX` |
| `org.todoKeywords` | `TODO IN-PROGRESS WAITING \| DONE CANCELED` | `DOTSHELL_ORG_TODO_KEYWORDS` |
