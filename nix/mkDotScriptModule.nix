{ lib }:

pkgs:

{
  mkDotScriptModule =
    { name
    , src
    , version ? "1.0.0"
    , meta ? { }
    }:
    pkgs.stdenvNoCC.mkDerivation {
      pname = "dotshell-module-${name}";
      inherit version src;
      dontBuild = true;
      installPhase = ''
        runHook preInstall
        dest="$out/share/dotshell/Modules/${name}"
        mkdir -p "$dest"
        cp -R . "$dest/"
        runHook postInstall
      '';
      meta = {
        description = "DotScript module ${name} for Dot Shell on NixOS";
        platforms = lib.platforms.linux;
      } // meta;
    };
}
