{ config, lib, pkgs, ... }:

let
  cfg = config.programs.dotshell;
  resolved = import ./resolve-module-packages.nix { inherit lib pkgs; } {
    inherit (cfg) packages modules;
  };
  modulePathPackages = cfg.modules ++ resolved.packages;
  moduleEnv = pkgs.symlinkJoin {
    name = "dotshell-modules";
    paths = modulePathPackages;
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
        enableNix = cfg.nixIntegration.enable;
        enableDocs = cfg.docs.enable;
        enableEditor = editorEnabled;
        enableArchive = cfg.archive.enable;
        enableOrg = cfg.org.enable;
      }
    else
      cfg.package;

  jobCommand = job:
    let
      outputArg = lib.optionalString (job.outputPath != null) " -OutputPath '${job.outputPath}'";
      extra = lib.concatStringsSep " " job.extraArgs;
    in
    if job.type == "web" then
      "${archivePackage}/bin/dotsh -NoProfile -Command \"Save-DotWebArchive -Url '${job.url}'${outputArg} ${extra}\""
    else
      "${archivePackage}/bin/dotsh -NoProfile -Command \"Save-DotMediaArchive -Url '${job.url}' -Kind ${job.kind}${outputArg} ${extra}\"";
in
{
  options.programs.dotshell = {
    enable = lib.mkEnableOption "Dot Shell on NixOS";

    package = lib.mkOption {
      type = lib.types.package;
      default = if pkgs ? dotshell then pkgs.dotshell else pkgs.callPackage ./dotshell.nix {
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
      type = lib.types.either
        (lib.types.functionTo (lib.types.listOf lib.types.package))
        (lib.types.listOf lib.types.package);
      default = [ ];
      description = "Dot Shell packages as a derivation list or a ps: [ ps.name ] selector. Non-Dot-Shell derivations are installed onto PATH.";
      example = lib.literalExpression "ps: [ ps.hello-dotscript ]";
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
        description = "Bundle yt-dlp, ffmpeg, gallery-dl, and streamlink on the Dot Shell PATH.";
      };

      enableDiscTools = lib.mkOption {
        type = lib.types.bool;
        default = true;
        description = "Bundle cdparanoia, flac, lsdvd, and dvdbackup on the Dot Shell PATH.";
      };

      enableMakeMkv = lib.mkOption {
        type = lib.types.bool;
        default = false;
        description = "Opt-in unfree MakeMKV (pkgs.makemkv). Also loads the sg kernel module for optical drives.";
      };

      storagePath = lib.mkOption {
        type = lib.types.str;
        default = "";
        description = "Sets DOTSHELL_ARCHIVE_DIR. Empty keeps the default $XDG_DATA_HOME/dotshell/archives.";
      };

      jobs = lib.mkOption {
        type = lib.types.attrsOf (lib.types.submodule {
          options = {
            type = lib.mkOption {
              type = lib.types.enum [ "web" "media" ];
              description = "Archive job kind.";
            };
            url = lib.mkOption {
              type = lib.types.str;
              description = "Source URL to archive.";
            };
            kind = lib.mkOption {
              type = lib.types.str;
              default = "Auto";
              description = "Media kind passed to Save-DotMediaArchive.";
            };
            schedule = lib.mkOption {
              type = lib.types.str;
              default = "daily";
              description = "systemd OnCalendar schedule.";
            };
            extraArgs = lib.mkOption {
              type = lib.types.listOf lib.types.str;
              default = [ ];
              description = "Extra cmdlet arguments.";
            };
            outputPath = lib.mkOption {
              type = lib.types.nullOr lib.types.str;
              default = null;
              description = "Optional output directory for the job.";
            };
          };
        });
        default = { };
        description = "Declarative recurring archive jobs backed by systemd timers.";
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
    environment.systemPackages = [ archivePackage ]
      ++ archiveTools
      ++ resolved.packages
      ++ resolved.extraPackages
      ++ resolved.runtimeDeps
      ++ lib.optional cfg.docs.enable pkgs.sqlite
      ++ lib.optional editorEnabled editorPackage
      ++ cfg.editor.extraLspServers
      ++ cfg.editor.extraFormatters;
    environment.pathsToLink = [ "/share/dotshell/Modules" ]
      ++ lib.optional cfg.docs.enable "/share/dotshell/docsets";
    environment.shells = lib.mkIf cfg.defaultShell [ "${archivePackage}/bin/dotsh" ];

    boot.kernelModules = lib.optionals (cfg.archive.enable && cfg.archive.enableMakeMkv) [ "sg" ];

    environment.sessionVariables = {
      DOTSHELL_MODULE_PATH = lib.concatStringsSep ":" (
        [ "/run/current-system/sw/share/dotshell/Modules" ]
        ++ lib.optional (modulePathPackages != [ ]) "${moduleEnv}/share/dotshell/Modules"
      );
      DOTSHELL_ALLOW_IMPERATIVE_INSTALL = lib.mkIf (!cfg.nixIntegration.allowImperativeInstall) "0";
      DOTSHELL_DEFAULT_FLAKE = lib.mkIf (cfg.nixIntegration.defaultFlake != null) cfg.nixIntegration.defaultFlake;
      DOTSHELL_DOCSET_PATH = lib.mkIf cfg.docs.enable (lib.concatStringsSep ":" (
        [ "/run/current-system/sw/share/dotshell/docsets" ]
        ++ lib.optional (cfg.docs.docsets != [ ]) "${docsetEnv}/share/dotshell/docsets"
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

    systemd.services = lib.mapAttrs' (name: job: lib.nameValuePair "dotshell-archive-${name}" {
      description = "Dot Shell archive job ${name}";
      serviceConfig = {
        Type = "oneshot";
        ExecStart = jobCommand job;
      };
    }) (lib.optionalAttrs cfg.archive.enable cfg.archive.jobs);

    systemd.timers = lib.mapAttrs' (name: job: lib.nameValuePair "dotshell-archive-${name}" {
      wantedBy = [ "timers.target" ];
      timerConfig = {
        OnCalendar = job.schedule;
        Persistent = true;
      };
    }) (lib.optionalAttrs cfg.archive.enable cfg.archive.jobs);

    environment.etc = {
      "dotshell/profile.ds".text = cfg.systemProfile;
    } // lib.mapAttrs' (name: value: lib.nameValuePair "dotshell/${name}" { text = value; }) cfg.dotfiles;

    systemd.tmpfiles.rules = [
      "d /etc/dotshell 0755 root root -"
    ];
  };
}
