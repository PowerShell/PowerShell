{ lib
, pkgs
, wrapNeovim
, neovim-unwrapped
, neovimUtils
, vimPlugins
, makeWrapper
, symlinkJoin
, extraPackages ? [ ]
}:

let
  treesitter = vimPlugins.nvim-treesitter.withPlugins (p: [
    p.nix
    p.bash
    p.c_sharp
    p.scala
    p.typescript
    p.tsx
    p.javascript
    p.json
    p.yaml
    p.toml
    p.markdown
    p.markdown_inline
    p.lua
    p.python
    p.dockerfile
    p.gitcommit
    p.diff
    p.vim
    p.vimdoc
  ] ++ lib.optional (p ? org) p.org);

  orgmodePlugin =
    if vimPlugins ? orgmode then vimPlugins.orgmode
    else if vimPlugins ? nvim-orgmode then vimPlugins.nvim-orgmode
    else null;

  plugins = [
    treesitter
    vimPlugins.nvim-lspconfig
    vimPlugins.telescope-nvim
    vimPlugins.telescope-fzf-native-nvim
    vimPlugins.plenary-nvim
    vimPlugins.conform-nvim
    vimPlugins.neo-tree-nvim
    vimPlugins.nui-nvim
    vimPlugins.nvim-web-devicons
    vimPlugins.gitsigns-nvim
  ] ++ lib.optional (orgmodePlugin != null) orgmodePlugin;

  initLua = builtins.readFile ./editor-config/init.lua;

  nixLanguageServer =
    if pkgs ? nixd then pkgs.nixd
    else if pkgs ? nil then pkgs.nil
    else pkgs.nixd;

  nixFormatter =
    if pkgs ? "nixfmt-rfc-style" then pkgs.nixfmt-rfc-style
    else pkgs.nixfmt;

  bundledTools = [
    pkgs.ripgrep
    pkgs.fd
    nixLanguageServer
    nixFormatter
    pkgs.shfmt
    pkgs.lua-language-server
    pkgs.stylua
  ] ++ extraPackages;

  # Requested stable wrapper path: makeNeovimConfig feeds wrapNeovim.
  neovimConfig = neovimUtils.makeNeovimConfig {
    withPython3 = false;
    withNodeJs = false;
    withRuby = false;
    customLuaRC = initLua;
    customRC = "";
    plugins = plugins;
  };

  wrappedNeovim = wrapNeovim neovim-unwrapped (neovimConfig // {
    plugins = plugins;
    luaRcContent = neovimConfig.luaRcContent or initLua;
    wrapRc = true;
    autoconfigure = true;
    extraName = "-dotshell";
    withPython3 = false;
    withNodeJs = false;
    withRuby = false;
  });

  editor = symlinkJoin {
    name = "dotshell-editor";
    paths = [ wrappedNeovim ];
    nativeBuildInputs = [ makeWrapper ];
    postBuild = ''
      wrapProgram $out/bin/nvim \
        --prefix PATH : ${lib.makeBinPath bundledTools} \
        --set-default DOTSHELL_EDITOR_FORMAT_ON_SAVE 1 \
        --set DOTSHELL_EDITOR dotshell-editor \
        --set-default DOTSHELL_ORG_DIR "~/org" \
        --set-default DOTSHELL_ORG_INBOX "~/org/inbox.org" \
        --set-default DOTSHELL_ORG_TODO_KEYWORDS "TODO IN-PROGRESS WAITING | DONE CANCELED"

      cat > $out/bin/dotshell-editor <<EOF
      #!${pkgs.runtimeShell}
      exec $out/bin/nvim "\$@"
      EOF
      chmod +x $out/bin/dotshell-editor
    '';
    meta = {
      description = "Zero-config Neovim editor bundled with Dot Shell";
      license = lib.licenses.mit;
      platforms = lib.platforms.linux;
      mainProgram = "dotshell-editor";
    };
  };
in
editor
