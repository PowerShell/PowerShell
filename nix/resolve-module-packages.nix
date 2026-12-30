{ lib, pkgs }:

{ packages ? [ ], modules ? [ ] }:

let
  packaging = import ./packaging.nix { inherit lib; } pkgs;
  packageSet = pkgs.dotshellPackages or packaging.dotshellPackages;
  selected =
    if lib.isFunction packages then packages packageSet
    else packages;
  isDotShellPackage = pkg: (pkg.dotshellPackage or false) || (pkg.passthru.dotshellPackage or false);
  selectedDotShell = lib.filter isDotShellPackage selected;
  extraPackages = lib.filter (pkg: !(isDotShellPackage pkg)) selected;
  combined = selectedDotShell ++ modules;
  closure = packaging.collectClosure combined;
in
{
  inherit extraPackages;
  inherit (closure) packages runtimeDeps;
  modulePaths = map (pkg: "${pkg}/share/dotshell/Modules") closure.packages;
}
