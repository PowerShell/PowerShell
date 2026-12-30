{
  description = "Scaffolded Dot Shell package";

  inputs.nixpkgs.url = "github:NixOS/nixpkgs/nixos-unstable";
  inputs.dotshell.url = "github:joseph-redmond/PowerShell";

  outputs = { self, nixpkgs, dotshell }:
    let
      systems = [ "x86_64-linux" "aarch64-linux" ];
      forAllSystems = nixpkgs.lib.genAttrs systems;
    in
    {
      packages = forAllSystems (system:
        let
          pkgs = import nixpkgs {
            inherit system;
            overlays = [ dotshell.overlays.default ];
          };
        in
        {
          default = pkgs.callPackage ./package.nix { };
        });
    };
}
