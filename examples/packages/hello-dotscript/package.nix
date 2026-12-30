{ lib, buildDotShellPackage }:

buildDotShellPackage {
  pname = "hello-dotscript";
  moduleName = "HelloDotscript";
  version = "1.0.0";
  src = ./.;
  kind = "script";
  description = "Example pure DotScript package for Dot Shell";
  license = "MIT";
  homepage = "https://github.com/joseph-redmond/PowerShell";

  meta = {
    description = "Example pure DotScript package for Dot Shell";
    license = lib.licenses.mit;
    platforms = lib.platforms.linux;
  };
}
