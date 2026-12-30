# NixOS integration

`programs.dotshell` is the center of a Dot Shell installation on NixOS.

## Options

| Option | Default | Meaning |
| --- | --- | --- |
| `enable` | `false` | Install Dot Shell |
| `package` | flake `dotshell` | Package that provides `dotsh` |
| `modules` | `[ ]` | DotScript modules joined onto `DOTSHELL_MODULE_PATH` |
| `packages` | `[ ]` | Dot Shell packages as a list or `ps: [ ps.name ]` selector; other derivations still install onto `PATH` |
| `defaultShell` | `false` | Add `dotsh` to `environment.shells` |
| `systemProfile` | `""` | Contents of `/etc/dotshell/profile.ds` |
| `dotfiles` | `{ }` | Extra files under `/etc/dotshell` |
| `nixIntegration.enable` | `true` | Keep `DotShell.Nix` available |
| `nixIntegration.defaultFlake` | `null` | Default flake for cmdlets |
| `nixIntegration.allowImperativeInstall` | `true` | When false, set `DOTSHELL_ALLOW_IMPERATIVE_INSTALL=0` |
| `docs.enable` | `true` | Enable `DotShell.Docs` and system docset discovery |
| `docs.docsets` | `[ ]` | Docset packages joined onto `DOTSHELL_DOCSET_PATH` |
| `docs.extraFeedUrls` | `[ ]` | Extra `Find-DotDocset` catalog feeds |
| `editor.enable` | `true` | Install the bundled `dotshell-editor` |
| `editor.setDefaultEditor` | `true` | Set `EDITOR` and `VISUAL` to `dotshell-editor` |
| `editor.formatOnSave` | `true` | Enable format-on-save in the bundled editor |
| `archive.enable` | `true` | Keep `DotShell.Archive` and bundled tools available |
| `archive.enableMakeMkv` | `false` | Opt-in unfree MakeMKV and load the `sg` kernel module |
| `archive.jobs` | `{ }` | systemd timers for recurring web or media archives |
| `org.enable` | `true` | Export Org-mode environment variables |
| `org.directory` | `~/org` | `DOTSHELL_ORG_DIR` |
| `org.defaultNotesFile` | `$DOTSHELL_ORG_DIR/inbox.org` | `DOTSHELL_ORG_INBOX` |
| `org.todoKeywords` | `TODO IN-PROGRESS WAITING \| DONE CANCELED` | `DOTSHELL_ORG_TODO_KEYWORDS` |

The module also sets:

- `environment.pathsToLink` including `/share/dotshell/Modules` and `/share/dotshell/docsets`
- `DOTSHELL_MODULE_PATH` including `/run/current-system/sw/share/dotshell/Modules`
- `DOTSHELL_DOCSET_PATH` including `/run/current-system/sw/share/dotshell/docsets`

## Home Manager on NixOS

`homeManagerModules.default` writes per-user files under `~/.config/dotshell/` and can install user modules. It still discovers the NixOS system module path.

## Impermanence and XDG layout

| Role | Path |
| --- | --- |
| Config / profiles | `~/.config/dotshell` |
| Data / user modules / Nix profile | `~/.local/share/dotshell` |
| State | `~/.local/state/dotshell` |
| Cache | `~/.cache/dotshell` |
| System profile | `/etc/dotshell/profile.ds` |
| System modules | `/run/current-system/sw/share/dotshell/Modules` |

Persist the XDG directories on impermanent hosts. Keep `/etc/dotshell` and system modules in the NixOS configuration.

## Hardened server mode

```nix
programs.dotshell = {
  enable = true;
  nixIntegration.allowImperativeInstall = false;
};
```

Interactive `Install-DotModule` and `Uninstall-DotModule` then fail with a clear error. Declare modules in the system or Home Manager configuration instead.

## Module discovery order

1. `DOTSHELL_MODULE_PATH`
2. Existing `PSModulePath` entries
3. `/run/current-system/sw/share/dotshell/Modules`
4. Home Manager `/etc/profiles/per-user/$USER/share/dotshell/Modules`
5. `~/.nix-profile/share/dotshell/Modules`
6. `~/.local/share/dotshell/profile/share/dotshell/Modules`
7. Bundled `$out/share/dotshell/Modules` and `$PSHOME/Modules`
