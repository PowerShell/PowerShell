{ config, lib, pkgs, ... }:

let
  cfg = config.programs.dotshell;
  resolved = import ./resolve-module-packages.nix { inherit lib pkgs; } {
    packages = cfg.packages;
    modules = cfg.modules;
  };
  editorEnabled = cfg.enable && cfg.editor.enable;
  extraEditorLua = pkgs.writeText "dotshell-editor-extra.lua" cfg.editor.extraLuaConfig;
  editorPackage =
    if cfg.editor.extraLspServers == [ ] && cfg.editor.extraFormatters == [ ] then
      cfg.editor.package
    else
      pkgs.symlinkJoin {
        name = "dotshell-editor-with-extras";
        paths = [ cfg.editor.package ];
        nativeBuildInputs = [ pkgs.makeWrapper ];
        postBuild = ''
          for bin in $out/bin/dotshell-editor $out/bin/nvim; do
            if [ -e "$bin" ]; then
              wrapProgram "$bin" \
                --prefix PATH : ${lib.makeBinPath (cfg.editor.extraLspServers ++ cfg.editor.extraFormatters)}
            fi
          done
        '';
      };

  archiveLib = import ./archiver.nix {
    inherit lib;
    inherit (pkgs) yt-dlp ffmpeg-headless gallery-dl streamlink cdparanoia flac lsdvd dvdbackup;
  };

  archiveTools = lib.optionals cfg.archive.enable (
    archiveLib.mkArchiveTools {
      inherit (cfg.archive) enableMediaTools enableDiscTools;
      extraTools = lib.optionals cfg.archive.enableMakeMkv [ pkgs.makemkv ];
    }
  );

  archivePackage =
    if cfg.package ? dotshellConfigurable && cfg.package.dotshellConfigurable then
      cfg.package.override {
        inherit archiveTools;
        dotshellEditor = if editorEnabled then editorPackage else null;
        enableNix = true;
        enableDocs = cfg.docs.enable;
        enableEditor = editorEnabled;
        enableArchive = cfg.archive.enable;
        enableOrg = cfg.org.enable;
      }
    else
      cfg.package;
in
{
  options.programs.dotshell = {
    enable = lib.mkEnableOption "Dot Shell via Home Manager on NixOS";

    package = lib.mkOption {
      type = lib.types.package;
      default = if pkgs ? dotshell then pkgs.dotshell else pkgs.callPackage ./dotshell.nix {
        libpsl-native = pkgs.callPackage ./libpsl-native.nix { };
        mkDotScriptModule = (import ./mkDotScriptModule.nix { inherit lib; } pkgs).mkDotScriptModule;
      };
    };

    modules = lib.mkOption {
      type = lib.types.listOf lib.types.package;
      default = [ ];
    };

    packages = lib.mkOption {
      type = lib.types.either
        (lib.types.functionTo (lib.types.listOf lib.types.package))
        (lib.types.listOf lib.types.package);
      default = [ ];
      description = "Dot Shell packages as a derivation list or a ps: [ ps.name ] selector.";
      example = lib.literalExpression "ps: [ ps.hello-dotscript ]";
    };

    profile = lib.mkOption {
      type = lib.types.lines;
      default = "";
      description = "Contents of ~/.config/dotshell/profile.ds.";
    };

    dotfiles = lib.mkOption {
      type = lib.types.attrsOf lib.types.str;
      default = { };
      description = "Per-user files installed under ~/.config/dotshell.";
    };

    allowImperativeInstall = lib.mkOption {
      type = lib.types.bool;
      default = true;
    };

    docs = {
      enable = lib.mkOption {
        type = lib.types.bool;
        default = true;
      };

      docsets = lib.mkOption {
        type = lib.types.listOf lib.types.package;
        default = [ ];
      };

      extraFeedUrls = lib.mkOption {
        type = lib.types.listOf lib.types.str;
        default = [ ];
      };
    };

    editor = {
      enable = lib.mkOption {
        type = lib.types.bool;
        default = true;
        description = "Install the bundled dotshell-editor.";
      };

      package = lib.mkOption {
        type = lib.types.package;
        default = if pkgs ? dotshell-editor then pkgs.dotshell-editor else pkgs.callPackage ./editor.nix { };
        description = "Editor package providing dotshell-editor.";
      };

      setDefaultEditor = lib.mkOption {
        type = lib.types.bool;
        default = true;
        description = "Set EDITOR and VISUAL to dotshell-editor.";
      };

      formatOnSave = lib.mkOption {
        type = lib.types.bool;
        default = true;
        description = "Enable format-on-save in the bundled editor.";
      };

      extraLspServers = lib.mkOption {
        type = lib.types.listOf lib.types.package;
        default = [ ];
        description = "Extra language servers added to the editor PATH.";
      };

      extraFormatters = lib.mkOption {
        type = lib.types.listOf lib.types.package;
        default = [ ];
        description = "Extra formatters added to the editor PATH.";
      };

      extraLuaConfig = lib.mkOption {
        type = lib.types.lines;
        default = "";
        description = "Extra Lua sourced after the bundled editor configuration.";
      };
    };

    archive = {
      enable = lib.mkOption {
        type = lib.types.bool;
        default = true;
        description = "Enable the built-in DotShell.Archive suite.";
      };

      enableMediaTools = lib.mkOption {
        type = lib.types.bool;
        default = true;
      };

      enableDiscTools = lib.mkOption {
        type = lib.types.bool;
        default = true;
      };

      enableMakeMkv = lib.mkOption {
        type = lib.types.bool;
        default = false;
        description = "Opt-in unfree MakeMKV. Optical drive kernel modules remain a NixOS-level setting.";
      };

      storagePath = lib.mkOption {
        type = lib.types.str;
        default = "";
        description = "Sets DOTSHELL_ARCHIVE_DIR. Empty keeps the default $XDG_DATA_HOME/dotshell/archives.";
      };
    };

    org = {
      enable = lib.mkOption {
        type = lib.types.bool;
        default = true;
        description = "Enable built-in Org-mode agenda, capture, and DOTSHELL_ORG_* environment variables.";
      };

      directory = lib.mkOption {
        type = lib.types.str;
        default = "~/org";
        description = "Org directory exported as DOTSHELL_ORG_DIR.";
      };

      defaultNotesFile = lib.mkOption {
        type = lib.types.str;
        default = "$DOTSHELL_ORG_DIR/inbox.org";
        description = "Default capture file exported as DOTSHELL_ORG_INBOX.";
      };

      todoKeywords = lib.mkOption {
        type = lib.types.str;
        default = "TODO IN-PROGRESS WAITING | DONE CANCELED";
        description = "TODO keyword sequence exported as DOTSHELL_ORG_TODO_KEYWORDS.";
      };
    };
  };

  config = lib.mkIf cfg.enable {
    home.packages = [ archivePackage ]
      ++ cfg.modules
      ++ archiveTools
      ++ resolved.packages
      ++ resolved.extraPackages
      ++ resolved.runtimeDeps
      ++ cfg.docs.docsets
      ++ lib.optional cfg.docs.enable pkgs.sqlite
      ++ lib.optional editorEnabled editorPackage
      ++ cfg.editor.extraLspServers
      ++ cfg.editor.extraFormatters;

    home.sessionVariables = {
      DOTSHELL_MODULE_PATH = lib.concatStringsSep ":" (
        [ "/run/current-system/sw/share/dotshell/Modules" ]
        ++ lib.optional (cfg.modules != [ ] || resolved.packages != [ ]) "${pkgs.symlinkJoin { name = "dotshell-user-modules"; paths = cfg.modules ++ resolved.packages; }}/share/dotshell/Modules"
      );
      DOTSHELL_ALLOW_IMPERATIVE_INSTALL = lib.mkIf (!cfg.allowImperativeInstall) "0";
      DOTSHELL_DOCSET_PATH = lib.mkIf cfg.docs.enable (lib.concatStringsSep ":" (
        [ "/run/current-system/sw/share/dotshell/docsets" ]
        ++ lib.optional (cfg.docs.docsets != [ ]) "${pkgs.symlinkJoin { name = "dotshell-user-docsets"; paths = cfg.docs.docsets; }}/share/dotshell/docsets"
      ));
      DOTSHELL_DOCSET_FEED_URLS = lib.mkIf (cfg.docs.enable && cfg.docs.extraFeedUrls != [ ]) (
        lib.concatStringsSep "\n" cfg.docs.extraFeedUrls
      );
      DOTSHELL_EDITOR = lib.mkIf editorEnabled "${editorPackage}/bin/dotshell-editor";
      DOTSHELL_EDITOR_FORMAT_ON_SAVE = lib.mkIf editorEnabled (if cfg.editor.formatOnSave then "1" else "0");
      DOTSHELL_EDITOR_EXTRA_LUA = lib.mkIf (editorEnabled && cfg.editor.extraLuaConfig != "") "${extraEditorLua}";
      DOTSHELL_ORG_DIR = lib.mkIf cfg.org.enable cfg.org.directory;
      DOTSHELL_ORG_INBOX = lib.mkIf cfg.org.enable cfg.org.defaultNotesFile;
      DOTSHELL_ORG_TODO_KEYWORDS = lib.mkIf cfg.org.enable cfg.org.todoKeywords;
      EDITOR = lib.mkIf (editorEnabled && cfg.editor.setDefaultEditor) "${editorPackage}/bin/dotshell-editor";
      VISUAL = lib.mkIf (editorEnabled && cfg.editor.setDefaultEditor) "${editorPackage}/bin/dotshell-editor";
      DOTSHELL_ARCHIVE_DIR = lib.mkIf (cfg.archive.enable && cfg.archive.storagePath != "") cfg.archive.storagePath;
    };

    xdg.configFile = {
      "dotshell/profile.ds".text = cfg.profile;
    } // lib.mapAttrs' (name: value: lib.nameValuePair "dotshell/${name}" { text = value; }) cfg.dotfiles;

    xdg.dataFile."dotshell/.keep".text = "";
    xdg.stateFile."dotshell/.keep".text = "";
    xdg.cacheFile."dotshell/.keep".text = "";
  };
}
