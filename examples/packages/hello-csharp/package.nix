{ lib, buildDotShellPackage, dotshell ? null }:

buildDotShellPackage {
  pname = "hello-csharp";
  moduleName = "HelloCsharp";
  version = "1.0.0";
  src = ./.;
  kind = "binary";
  projectFile = "HelloCsharp.csproj";
  nugetDeps = ./deps.json;
  inherit dotshell;
  description = "Example C# binary cmdlet package for Dot Shell";
  license = "MIT";
  homepage = "https://github.com/joseph-redmond/PowerShell";

  meta = {
    description = "Example C# binary cmdlet package for Dot Shell";
    license = lib.licenses.mit;
    platforms = lib.platforms.linux;
  };
}
