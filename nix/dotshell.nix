{ lib
, buildDotnetModule
, dotnetCorePackages
, autoPatchelfHook
, stdenv
, icu
, openssl
, sqlite
, libpsl-native
, mkDotScriptModule
, dotshellEditor ? null
, archiveTools ? [ ]
, enableNix ? true
, enableDocs ? true
, enableEditor ? true
, enableArchive ? true
, enableOrg ? true
}:

buildDotnetModule rec {
  pname = "dotshell";
  version = "7.7.1";
  src = ../.;
  projectFile = "src/powershell-unix/powershell-unix.csproj";
  nugetDeps = ./deps.json;
  dotnet-sdk = dotnetCorePackages.sdk_11_0;
  dotnet-runtime = dotnetCorePackages.runtime_11_0;
  executables = [ "dotsh" ];
  linkNuGetPackagesAndSources = "1";
  dotnetFlags = [ "-p:ReleaseTag=7.7.1" "-p:ErrorOnDuplicatePublishOutputFiles=false" ];
  nativeBuildInputs = [ autoPatchelfHook ];
  buildInputs = [ libpsl-native stdenv.cc.cc.lib icu openssl ];

  postConfigure = ''
    dotnet restore src/ResGen/ResGen.csproj -p:NuGetAudit=false
    dotnet restore src/TypeCatalogGen/TypeCatalogGen.csproj -p:NuGetAudit=false
    dotnet restore src/Modules/PSGalleryModules.csproj -p:NuGetAudit=false
  '';

  preBuild = ''
    export DOTNET_CLI_TELEMETRY_OPTOUT=1
    bash tools/dotshell-prepare.sh
  '';

  makeWrapperArgs = [
    "--prefix" "DOTSHELL_MODULE_PATH" ":" "${placeholder "out"}/share/dotshell/Modules"
    "--set" "DOTNET_CLI_TELEMETRY_OPTOUT" "1"
    "--prefix" "LD_LIBRARY_PATH" ":" "${libpsl-native}/lib"
  ] ++ lib.optionals enableDocs [
    "--prefix" "PATH" ":" "${sqlite}/bin"
  ] ++ lib.optionals (enableEditor && dotshellEditor != null) [
    "--prefix" "PATH" ":" "${dotshellEditor}/bin"
    "--set-default" "DOTSHELL_EDITOR" "${dotshellEditor}/bin/dotshell-editor"
  ] ++ lib.optionals (archiveTools != [ ]) [
    "--prefix" "PATH" ":" (lib.makeBinPath archiveTools)
  ];

  postInstall = ''
    mkdir -p "${placeholder "out"}/share/dotshell/Modules" "$out/lib/dotshell-sdk"
    for module in DotShell.Nix DotShell.Deploy DotShell.Docs DotShell.Edit DotShell.Archive DotShell.Org; do
      mv "$out/lib/dotshell/Modules/$module" "$out/share/dotshell/Modules/"
    done
    cp "$out/lib/dotshell/System.Management.Automation.dll" "$out/lib/dotshell-sdk/"
    for module in PSReadLine Microsoft.PowerShell.Archive Microsoft.PowerShell.ThreadJob; do
      case "$module" in
        PSReadLine) source="$NUGET_PACKAGES/psreadline/2.4.5" ;;
        Microsoft.PowerShell.Archive) source="$NUGET_PACKAGES/microsoft.powershell.archive/1.2.7" ;;
        Microsoft.PowerShell.ThreadJob) source="$NUGET_PACKAGES/microsoft.powershell.threadjob/2.2.0" ;;
      esac
      mkdir -p "$out/share/dotshell/Modules/$module"
      cp -R "$source/." "$out/share/dotshell/Modules/$module/"
    done
    for module in ${lib.concatStringsSep " " (
      lib.optionals (!enableNix) [ "DotShell.Nix" "DotShell.Deploy" ]
      ++ lib.optional (!enableDocs) "DotShell.Docs"
      ++ lib.optional (!enableEditor) "DotShell.Edit"
      ++ lib.optional (!enableArchive) "DotShell.Archive"
      ++ lib.optional (!enableOrg) "DotShell.Org"
    )}; do
      rm -rf "$out/lib/dotshell/Modules/$module"
    done
    ${lib.optionalString (!enableNix) ''rm -rf "$out/share/dotshell/Modules/DotShell.Nix" "$out/share/dotshell/Modules/DotShell.Deploy"''}
    ${lib.optionalString (!enableDocs) ''rm -rf "$out/share/dotshell/Modules/DotShell.Docs"''}
    ${lib.optionalString (!enableEditor) ''rm -rf "$out/share/dotshell/Modules/DotShell.Edit"''}
    ${lib.optionalString (!enableArchive) ''rm -rf "$out/share/dotshell/Modules/DotShell.Archive"''}
    ${lib.optionalString (!enableOrg) ''rm -rf "$out/share/dotshell/Modules/DotShell.Org"''}
  '';

  passthru = {
    dotshellConfigurable = true;
    shellPath = "/bin/dotsh";
    inherit mkDotScriptModule;
  };
  meta = {
    description = "NixOS-native DotScript shell";
    license = lib.licenses.mit;
    platforms = [ "x86_64-linux" "aarch64-linux" ];
    mainProgram = "dotsh";
  };
}
