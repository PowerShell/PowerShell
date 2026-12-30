{ config, lib, pkgs, ... }:

let
  cfg = config.programs.dotshell;
  moduleEnv = pkgs.symlinkJoin {
    name = "dotshell-modules";
    paths = cfg.modules;
  };
  docsetEnv = pkgs.symlinkJoin {
    name = "dotshell-docsets";
    paths = cfg.docs.docsets;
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
in
{
  options.programs.dotshell = {
    enable = lib.mkEnableOption "Dot Shell on NixOS";

    package = lib.mkOption {
      type = lib.types.package;
      default = pkgs.dotshell or pkgs.callPackage ./dotshell.nix {
        libpsl-native = pkgs.callPackage ./libpsl-native.nix { };
        mkDotScriptModule = (import ./mkDotScriptModule.nix { inherit lib; } pkgs).mkDotScriptModule;
      };
      description = "Dot Shell package providing /bin/dotsh.";
    };

    modules = lib.mkOption {
      type = lib.types.listOf lib.types.package;
      default = [ ];
      description = "DotScript modules composed onto DOTSHELL_MODULE_PATH.";
    };

    packages = lib.mkOption {
      type = lib.types.listOf lib.types.package;
      default = [ ];
      description = "Extra packages installed with Dot Shell.";
    };

    defaultShell = lib.mkOption {
      type = lib.types.bool;
      default = false;
      description = "Register Dot Shell as a login shell.";
    };

    systemProfile = lib.mkOption {
      type = lib.types.lines;
      default = "";
      description = "Contents of /etc/dotshell/profile.ds.";
    };

    dotfiles = lib.mkOption {
      type = lib.types.attrsOf lib.types.str;
      default = { };
      description = "System-wide Dot Shell files installed under /etc/dotshell.";
    };

    nixIntegration = {
      enable = lib.mkOption {
        type = lib.types.bool;
        default = true;
        description = "Enable the built-in DotShell.Nix and DotShell.Deploy modules.";
      };

      defaultFlake = lib.mkOption {
        type = lib.types.nullOr lib.types.str;
        default = null;
        description = "Default flake used by DotShell.Nix cmdlets.";
      };

      allowImperativeInstall = lib.mkOption {
        type = lib.types.bool;
        default = true;
        description = "When false, set DOTSHELL_ALLOW_IMPERATIVE_INSTALL=0 for hardened or impermanent hosts.";
      };
    };

    docs = {
      enable = lib.mkOption {
        type = lib.types.bool;
        default = true;
        description = "Enable the built-in DotShell.Docs docset viewer.";
      };

      docsets = lib.mkOption {
        type = lib.types.listOf lib.types.package;
        default = [ ];
        description = "Dash/Zeal docset packages composed onto DOTSHELL_DOCSET_PATH.";
      };

      extraFeedUrls = lib.mkOption {
        type = lib.types.listOf lib.types.str;
        default = [ ];
        description = "Extra Dash/Zeal catalog feed URLs for Find-DotDocset.";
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
        default = pkgs.dotshell-editor or pkgs.callPackage ./editor.nix { };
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
  };

  config = lib.mkIf cfg.enable {
    environment.systemPackages = [ cfg.package ]
      ++ cfg.packages
      ++ lib.optional cfg.docs.enable pkgs.sqlite
      ++ lib.optional editorEnabled editorPackage
      ++ cfg.editor.extraLspServers
      ++ cfg.editor.extraFormatters;
    environment.pathsToLink = [ "/share/dotshell/Modules" ]
      ++ lib.optional cfg.docs.enable "/share/dotshell/docsets";
    environment.shells = lib.mkIf cfg.defaultShell [ "${cfg.package}/bin/dotsh" ];

    environment.sessionVariables = {
      DOTSHELL_MODULE_PATH = lib.concatStringsSep ":" (
        [ "/run/current-system/sw/share/dotshell/Modules" ]
        ++ lib.optional (cfg.modules != [ ]) "${moduleEnv}/share/dotshell/Modules"
      );
      DOTSHELL_ALLOW_IMPERATIVE_INSTALL = lib.mkIf (!cfg.nixIntegration.allowImperativeInstall) "0";
      DOTSHELL_DEFAULT_FLAKE = lib.mkIf (cfg.nixIntegration.defaultFlake != null) cfg.nixIntegration.defaultFlake;
      DOTSHELL_DOCSET_PATH = lib.mkIf cfg.docs.enable (lib.concatStringsSep ":" (
        [ "/run/current-system/sw/share/dotshell/docsets" ]
        ++ lib.optional (cfg.docs.docsets != [ ]) "${docsetEnv}/share/dotshell/docsets"
      ));
      DOTSHELL_DOCSET_FEED_URLS = lib.mkIf (cfg.docs.enable && cfg.docs.extraFeedUrls != [ ]) (
        lib.concatStringsSep ":" cfg.docs.extraFeedUrls
      );
      DOTSHELL_EDITOR = lib.mkIf editorEnabled "${editorPackage}/bin/dotshell-editor";
      DOTSHELL_EDITOR_FORMAT_ON_SAVE = lib.mkIf editorEnabled (if cfg.editor.formatOnSave then "1" else "0");
      DOTSHELL_EDITOR_EXTRA_LUA = lib.mkIf (editorEnabled && cfg.editor.extraLuaConfig != "") "${extraEditorLua}";
      EDITOR = lib.mkIf (editorEnabled && cfg.editor.setDefaultEditor) "${editorPackage}/bin/dotshell-editor";
      VISUAL = lib.mkIf (editorEnabled && cfg.editor.setDefaultEditor) "${editorPackage}/bin/dotshell-editor";
    };

    environment.etc = {
      "dotshell/profile.ds".text = cfg.systemProfile;
    } // lib.mapAttrs' (name: value: lib.nameValuePair "dotshell/${name}" { text = value; }) cfg.dotfiles;

    systemd.tmpfiles.rules = [
      "d /etc/dotshell 0755 root root -"
    ];
  };
}
