{ config, lib, pkgs, ... }:

let
  cfg = config.programs.dotshell;
in
{
  options.programs.dotshell = {
    enable = lib.mkEnableOption "Dot Shell via Home Manager on NixOS";

    package = lib.mkOption {
      type = lib.types.package;
      default = pkgs.dotshell or pkgs.callPackage ./dotshell.nix {
        libpsl-native = pkgs.callPackage ./libpsl-native.nix { };
        mkDotScriptModule = (import ./mkDotScriptModule.nix { inherit lib; } pkgs).mkDotScriptModule;
      };
    };

    modules = lib.mkOption {
      type = lib.types.listOf lib.types.package;
      default = [ ];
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
  };

  config = lib.mkIf cfg.enable {
    home.packages = [ cfg.package ] ++ cfg.modules;

    home.sessionVariables = {
      DOTSHELL_MODULE_PATH = lib.concatStringsSep ":" (
        [ "/run/current-system/sw/share/dotshell/Modules" ]
        ++ lib.optional (cfg.modules != [ ]) "${pkgs.symlinkJoin { name = "dotshell-user-modules"; paths = cfg.modules; }}/share/dotshell/Modules"
      );
      DOTSHELL_ALLOW_IMPERATIVE_INSTALL = lib.mkIf (!cfg.allowImperativeInstall) "0";
    };

    xdg.configFile = {
      "dotshell/profile.ds".text = cfg.profile;
    } // lib.mapAttrs' (name: value: lib.nameValuePair "dotshell/${name}" { text = value; }) cfg.dotfiles;

    xdg.dataFile."dotshell/.keep".text = "";
    xdg.stateFile."dotshell/.keep".text = "";
    xdg.cacheFile."dotshell/.keep".text = "";
  };
}
