# Bundled editor

Dot Shell ships a zero-config Neovim editor so you can change NixOS and project files without installing an IDE.

`dotshell-editor` is a Nix-wrapped Neovim with:

- Treesitter grammars for Nix, shell, C#, Scala, TypeScript, and other common languages
- `nvim-lspconfig` language servers that attach only when the binary is already on `PATH`
- Telescope file, grep, buffer, and symbol pickers
- `conform.nvim` format-on-save
- Neo-tree file explorer
- Git signs

There is no plugin manager, no Mason, and no runtime download step. Plugins and helper tools (`ripgrep`, `fd`, `nixd`, `nixfmt`, `shfmt`, `lua-language-server`, `stylua`) come from Nix.

Project-specific tools from an `Enter-DotEnv` devShell, such as `metals`, `omnisharp`, `vtsls`, `prettier`, or `scalafmt`, attach automatically when they are on `PATH`.

## Launch

```sh
dotshell-editor ./flake.nix
```

From Dot Shell:

```powershell
Edit-DotFile ./flake.nix
edit .
Find-DotFile -Extension nix | Edit-DotFile
Search-DotText programs.dotshell | Edit-DotFile
```

Opening a directory starts Neo-tree. Persistent undo lives under `~/.local/state/dotshell/editor/undo`.
