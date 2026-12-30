{ stdenv, fetchurl, unzip, autoPatchelfHook, lib }:

let
  package = lib.findSingle
    (dep: lib.toLower dep.pname == "microsoft.powershell.native" && dep.version == "700.0.2")
    (throw "Missing Microsoft.PowerShell.Native dependency")
    (throw "Duplicate Microsoft.PowerShell.Native dependency")
    (builtins.fromJSON (builtins.readFile ./deps.json));
  rid = if stdenv.hostPlatform.isAarch64 then "linux-arm64" else "linux-x64";
in
stdenv.mkDerivation {
  pname = "libpsl-native";
  version = package.version;
  src = fetchurl { inherit (package) url hash; };
  nativeBuildInputs = [ unzip autoPatchelfHook ];
  buildInputs = [ stdenv.cc.cc.lib ];
  dontUnpack = true;
  installPhase = ''
    runHook preInstall
    mkdir -p "$out/lib"
    unzip -j "$src" "runtimes/${rid}/native/libpsl-native.so" -d "$out/lib"
    runHook postInstall
  '';
  meta = {
    description = "Native PowerShell runtime helpers";
    license = lib.licenses.mit;
    platforms = [ "x86_64-linux" "aarch64-linux" ];
  };
}
