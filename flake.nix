{
  description = "Dot Shell — NixOS-native DotScript shell";

  inputs.nixpkgs.url = "github:NixOS/nixpkgs/nixos-unstable";

  outputs = { self, nixpkgs }:
    let
      systems = [ "x86_64-linux" "aarch64-linux" ];
      forAllSystems = nixpkgs.lib.genAttrs systems;
      deployLib = import ./nix/deploy-lib.nix { inherit (nixpkgs) lib; };
    in
    {
      lib = {
        mkDotScriptModule = import ./nix/mkDotScriptModule.nix { inherit (nixpkgs) lib; };
        mkDotDocset = import ./nix/docs.nix { inherit (nixpkgs) lib; };
        inherit (deployLib) dotDeploy fromColmena activate defaultMeta;
      };

      overlays.default = final: prev: {
        dotshell = self.packages.${final.system}.dotshell;
        dotshell-editor = self.packages.${final.system}.dotshell-editor;
      };

      nixosModules.default = import ./nix/nixos-module.nix;
      homeManagerModules.default = import ./nix/home-manager-module.nix;

      packages = forAllSystems (system:
        let
          pkgs = import nixpkgs { inherit system; };
          libpsl-native = pkgs.callPackage ./nix/libpsl-native.nix { };
          dotshellEditor = pkgs.callPackage ./nix/editor.nix { };
          archiver = pkgs.callPackage ./nix/archiver.nix { };
          dotshell = pkgs.callPackage ./nix/dotshell.nix {
            inherit libpsl-native dotshellEditor;
            mkDotScriptModule = (self.lib.mkDotScriptModule pkgs).mkDotScriptModule;
            archiveTools = archiver.mkArchiveTools { };
          };
        in
        {
          inherit dotshell libpsl-native;
          dotshell-editor = dotshellEditor;
          default = dotshell;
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
          docs = pkgs.runCommand "dotshell-docs" { nativeBuildInputs = [ pkgs.mkdocs pkgs.python3Packages.mkdocs-material ]; } ''
            mkdocs build --strict -f ${./mkdocs.yml} -d $out
          '';
          deploy-magic-rollback = pkgs.testers.nixosTest (import ./nix/tests/deploy-magic-rollback.nix { inherit pkgs; });
        });
    };
}
