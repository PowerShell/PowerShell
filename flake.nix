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
          inherit dotshell libpsl-native dotshellPackages;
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
              pkgs.dotnetCorePackages.sdk_11_0
              pkgs.cmake
              pkgs.ninja
              pkgs.mkdocs
              pkgs.python3Packages.mkdocs-material
            ];
            DOTNET_CLI_TELEMETRY_OPTOUT = "1";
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
            mkdocs build --strict -f ${./mkdocs.yml} -d $out
          '';
          deploy-magic-rollback = pkgs.testers.nixosTest (import ./nix/tests/deploy-magic-rollback.nix { inherit pkgs; });
        });
    };
}
