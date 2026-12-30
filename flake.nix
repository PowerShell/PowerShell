{
  description = "Dot Shell — NixOS-native DotScript shell";

  inputs.nixpkgs.url = "github:NixOS/nixpkgs/nixos-unstable";

  outputs = { self, nixpkgs }:
    let
      systems = [ "x86_64-linux" "aarch64-linux" ];
      forAllSystems = nixpkgs.lib.genAttrs systems;
      deployLib = import ./nix/deploy-lib.nix { inherit (nixpkgs) lib; };
      packagingFor = pkgs: import ./nix/packaging.nix { inherit (nixpkgs) lib; } pkgs;
    in
    {
      lib = {
        mkDotScriptModule = import ./nix/mkDotScriptModule.nix { inherit (nixpkgs) lib; };
        mkDotDocset = import ./nix/docs.nix { inherit (nixpkgs) lib; };
        inherit (deployLib) dotDeploy fromColmena activate defaultMeta;
      };

      lib.buildDotShellPackage = pkgs: (packagingFor pkgs).buildDotShellPackage;

      overlays.default = final: prev:
        let
          packaging = packagingFor final;
        in
        {
          dotshell = self.packages.${final.system}.dotshell;
          dotshell-editor = self.packages.${final.system}.dotshell-editor;
          inherit (packaging) buildDotShellPackage dotshellPackages;
        };

      legacyPackages = forAllSystems (system: self.packages.${system}.dotshell.dotshellPackages);

      nixosModules.default = import ./nix/nixos-module.nix;
      homeManagerModules.default = import ./nix/home-manager-module.nix;

      templates.package = {
        path = ./templates/package;
        description = "nixpkgs-compliant Dot Shell package scaffold";
      };

      packages = forAllSystems (system:
        let
          pkgs = import nixpkgs { inherit system; };
          libpsl-native = pkgs.callPackage ./nix/libpsl-native.nix { };
          dotshellEditor = pkgs.callPackage ./nix/editor.nix { };
          archiver = pkgs.callPackage ./nix/archiver.nix { };
          packagingBase = packagingFor pkgs;
          dotshellBase = pkgs.callPackage ./nix/dotshell.nix {
            inherit libpsl-native dotshellEditor;
            mkDotScriptModule = packagingBase.mkDotScriptModule;
            archiveTools = archiver.mkArchiveTools { };
          };
          pkgsWithShell = pkgs // { dotshell = dotshellBase; };
          packaging = packagingFor pkgsWithShell;
          dotshellPackages = packaging.dotshellPackages;
          dotshell = dotshellBase.overrideAttrs (old: {
            passthru = (old.passthru or { }) // {
              inherit (packaging) buildDotShellPackage mkDotScriptModule dotshellPackages;
              withPackages = packaging.mkWithPackages dotshellBase dotshellPackages;
            };
          });
        in
        {
          inherit dotshell libpsl-native;
          dotshell-editor = dotshellEditor;
          hello-dotscript = dotshellPackages.hello-dotscript;
          hello-csharp = dotshellPackages.hello-csharp;
          default = dotshell;
        });

      hydraJobs = forAllSystems (system: {
        dotshell = self.packages.${system}.dotshell;
        hello-dotscript = self.packages.${system}.hello-dotscript;
        hello-csharp = self.packages.${system}.hello-csharp;
        docs = self.checks.${system}.docs;
      });

      devShells = forAllSystems (system:
        let
          pkgs = import nixpkgs { inherit system; };
        in
        {
          default = pkgs.mkShell {
            packages = [
              pkgs.git
              pkgs.patchelf
              pkgs.python3
              pkgs.powershell
              pkgs.dotnetCorePackages.sdk_11_0
              pkgs.cmake
              pkgs.ninja
              pkgs.mkdocs
              pkgs.python3Packages.mkdocs-material
            ];
            DOTNET_CLI_TELEMETRY_OPTOUT = "1";
            DOTSHELL_DYNAMIC_LINKER = pkgs.stdenv.cc.bintools.dynamicLinker;
            DOTSHELL_NATIVE_LIBRARY = "${self.packages.${system}.libpsl-native}/lib/libpsl-native.so";
            DOTNET_ROOT = "${pkgs.dotnetCorePackages.sdk_11_0}/share/dotnet";
          };
        });

      checks = forAllSystems (system:
        let
          pkgs = import nixpkgs { inherit system; };
        in
        {
          dotshell = self.packages.${system}.dotshell;
          hello-dotscript = self.packages.${system}.hello-dotscript;
          docs = pkgs.runCommand "dotshell-docs" { nativeBuildInputs = [ pkgs.mkdocs pkgs.python3Packages.mkdocs-material ]; } ''
            cd ${./.}
            mkdocs build --strict -f mkdocs.yml -d "$out"
          '';
          shell-smoke = pkgs.runCommand "dotshell-smoke" { } ''
            export HOME="$TMPDIR/home" XDG_CONFIG_HOME="$TMPDIR/config" XDG_STATE_HOME="$TMPDIR/state"
            mkdir -p "$HOME"
            shell=${self.packages.${system}.dotshell}/bin/dotsh
            printf "'dot-script-ok'\n" > "$TMPDIR/test.ds"
            test "$("$shell" -NoLogo -NoProfile -NonInteractive -File "$TMPDIR/test.ds")" = dot-script-ok
            "$shell" -NoLogo -NoProfile -NonInteractive -Command '
              $ErrorActionPreference = "Stop"
              foreach ($m in "DotShell.Nix","DotShell.Deploy","DotShell.Docs","DotShell.Edit","DotShell.Archive","DotShell.Org") {
                Import-Module $m
              }
              if ((1,2,3 | Measure-Object).Count -ne 3) { exit 1 }
              if ([Microsoft.PowerShell.Telemetry.ApplicationInsightsTelemetry]::CanSendTelemetry) { exit 1 }
            '
            composed=${self.packages.${system}.dotshell.withPackages (ps: [ ps.hello-dotscript ps.hello-csharp ])}
            "$composed/bin/dotsh" -NoLogo -NoProfile -NonInteractive -Command '
              $ErrorActionPreference = "Stop"
              if ((Get-HelloDotscript -Name Test) -notmatch "Hello, Test") { exit 1 }
              if ((Get-HelloCsharp -Name Test) -notmatch "Hello, Test") { exit 1 }
            '
            touch "$out"
          '';
          nixos-module = let
            evaluated = nixpkgs.lib.nixosSystem {
              inherit system;
              modules = [
                self.nixosModules.default
                { nixpkgs.overlays = [ self.overlays.default ];
                  system.stateVersion = "26.11";
                  programs.dotshell = {
                    enable = true;
                    defaultShell = true;
                    packages = ps: [ ps.hello-dotscript ];
                    editor.enable = false;
                    archive.enable = false;
                    nixIntegration.allowImperativeInstall = false;
                  };
                }
              ];
            };
          in pkgs.runCommand "dotshell-nixos-module" { } ''
            test "${evaluated.config.environment.sessionVariables.DOTSHELL_ALLOW_IMPERATIVE_INSTALL}" = 0
            touch "$out"
          '';
          deploy-magic-rollback = pkgs.testers.nixosTest (import ./nix/tests/deploy-magic-rollback.nix { inherit pkgs; });
        });
    };
}
