{ lib
, buildDotnetModule
, dotnetCorePackages
, makeWrapper
, libpsl-native
, mkDotScriptModule
, dotshellEditor ? null
, archiveTools ? [ ]
}:

buildDotnetModule rec {
  pname = "dotshell";
  version = "7.7.1";

  src = ../.;

  projectFile = "src/powershell-unix/powershell-unix.csproj";
  nugetDeps = ./deps.json;

  dotnet-sdk = dotnetCorePackages.sdk_11_0;
  dotnet-runtime = dotnetCorePackages.runtime_11_0;

  nativeBuildInputs = [ makeWrapper ];
  buildInputs = [ libpsl-native ];

  # PowerShell's Start-PSBuild generates CorePsTypeCatalog.cs before publish.
  preBuild = ''
    export DOTNET_CLI_TELEMETRY_OPTOUT=1
  '';

  postInstall = ''
    if [ -e $out/bin/dotsh ]; then
      wrapProgram $out/bin/dotsh \
        --set DOTNET_ROOT "${dotnetCorePackages.runtime_11_0}" \
        --prefix DOTSHELL_MODULE_PATH : "$out/share/dotshell/Modules" \
        --set DOTNET_CLI_TELEMETRY_OPTOUT 1 \
        ${lib.optionalString (dotshellEditor != null) ''--prefix PATH : "${dotshellEditor}/bin" --set-default DOTSHELL_EDITOR "${dotshellEditor}/bin/dotshell-editor"''} \
        ${lib.optionalString (archiveTools != [ ]) ''--prefix PATH : "${lib.makeBinPath archiveTools}"''}
    fi

    mkdir -p $out/share/dotshell/Modules $out/lib/dotshell-sdk
    if [ -d $out/lib/dotnet/dotshell/Modules ]; then
      cp -R $out/lib/dotnet/dotshell/Modules/. $out/share/dotshell/Modules/
    fi
    if [ -d $out/lib/dotshell/Modules ]; then
      cp -R $out/lib/dotshell/Modules/. $out/share/dotshell/Modules/
    fi

    mkdir -p $out/share/dotshell/Modules/DotShell.Deploy
    cp -R ${../src/Modules/Unix/DotShell.Deploy}/. $out/share/dotshell/Modules/DotShell.Deploy/
    if [ -f $out/lib/dotnet/dotshell/DotShell.Deploy.dll ]; then
      cp $out/lib/dotnet/dotshell/DotShell.Deploy.dll $out/share/dotshell/Modules/DotShell.Deploy/
    elif [ -f $out/lib/dotnet/dotshell/Modules/DotShell.Deploy/DotShell.Deploy.dll ]; then
      cp $out/lib/dotnet/dotshell/Modules/DotShell.Deploy/DotShell.Deploy.dll $out/share/dotshell/Modules/DotShell.Deploy/
    fi

    sma=$(find "$out" -name 'System.Management.Automation.dll' | head -n 1 || true)
    if [ -n "$sma" ]; then
      sdkDir=$(dirname "$sma")
      ln -sfn "$sdkDir/"*.dll $out/lib/dotshell-sdk/ || true
    fi
  '';

  passthru = {
    shellPath = "/bin/dotsh";
    inherit mkDotScriptModule;
    fetch-deps = {
      # Regenerated with: nix build .#dotshell.fetch-deps && ./result
      inherit nugetDeps;
    };
  };

  meta = {
    description = "Dot Shell: NixOS-native DotScript shell";
    license = lib.licenses.mit;
    platforms = lib.platforms.linux;
    mainProgram = "dotsh";
  };
}
