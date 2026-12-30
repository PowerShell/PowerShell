{ lib }:

pkgs:

let
  packaging = import ./packaging.nix { inherit lib; } pkgs;
in
{
  inherit (packaging) mkDotScriptModule buildDotShellPackage dotshellPackages setupHook;
}
