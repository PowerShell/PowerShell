{ lib, buildDotShellPackage }:

buildDotShellPackage {
  pname = "my-dot-package";
  moduleName = "MyDotPackage";
  version = "0.1.0";
  src = ./.;
  kind = "script";
  description = "Scaffolded Dot Shell package";
  license = "MIT";

  meta = {
    description = "Scaffolded Dot Shell package";
    license = lib.licenses.mit;
    platforms = lib.platforms.linux;
  };
}
