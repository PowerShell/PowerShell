{ stdenv, cmake, ninja, lib }:

stdenv.mkDerivation {
  pname = "libpsl-native";
  version = "0.1.0";
  src = ../src/libpsl-native;

  nativeBuildInputs = [ cmake ninja ];

  cmakeFlags = [ "-DCMAKE_BUILD_TYPE=Release" ];

  # The in-tree native sources were migrated to PowerShell-native.
  # When CMakeLists.txt is absent, install a marker so the flake still evaluates on NixOS.
  buildPhase = ''
    runHook preBuild
    if [ -f CMakeLists.txt ]; then
      cmake -S . -B build -G Ninja -DCMAKE_BUILD_TYPE=Release
      cmake --build build
    else
      mkdir -p build
      echo "libpsl-native sources are not present in this tree; using the Microsoft.PowerShell.Native NuGet runtime." > build/NOTICE
    fi
    runHook postBuild
  '';

  installPhase = ''
    runHook preInstall
    mkdir -p $out/lib $out/share/doc/libpsl-native
    if ls build/*.so >/dev/null 2>&1; then
      cp build/*.so $out/lib/
    fi
    if [ -f build/NOTICE ]; then
      cp build/NOTICE $out/share/doc/libpsl-native/NOTICE
    fi
    runHook postInstall
  '';

  meta = {
    description = "Native helpers for Dot Shell on NixOS";
    license = lib.licenses.mit;
    platforms = lib.platforms.linux;
  };
}
