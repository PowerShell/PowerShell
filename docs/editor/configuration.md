# Editor configuration

The bundled editor is enabled by default with `programs.dotshell`.

## NixOS

```nix
programs.dotshell = {
  enable = true;
  editor = {
    enable = true;
    setDefaultEditor = true;
    formatOnSave = true;
    extraLspServers = [ pkgs.metals pkgs.vtsls ];
    extraFormatters = [ pkgs.prettier pkgs.scalafmt ];
    extraLuaConfig = ''
      vim.opt.colorcolumn = "100"
    '';
  };
};
```

| Option | Default | Meaning |
| --- | --- | --- |
| `editor.enable` | `true` | Install `dotshell-editor` |
| `editor.package` | flake `dotshell-editor` | Editor package |
| `editor.setDefaultEditor` | `true` | Set `EDITOR` and `VISUAL` |
| `editor.formatOnSave` | `true` | Format on save |
| `editor.extraLspServers` | `[ ]` | Extra language servers on the editor `PATH` |
| `editor.extraFormatters` | `[ ]` | Extra formatters on the editor `PATH` |
| `editor.extraLuaConfig` | `""` | Extra Lua loaded after the bundled config |

Home Manager on NixOS exposes the same `programs.dotshell.editor` options.

## Environment

| Variable | Meaning |
| --- | --- |
| `DOTSHELL_EDITOR` | Editor launched by `Edit-DotFile` |
| `DOTSHELL_EDITOR_FORMAT_ON_SAVE=0` | Disable format-on-save |
| `DOTSHELL_EDITOR_EXTRA_LUA` | Path to extra Lua configuration |
| `DOTSHELL_EDITOR_NO_TREE=1` | Skip auto-opening Neo-tree |

`EDITOR` and `VISUAL` are fallbacks when `dotshell-editor` is not on `PATH`.
