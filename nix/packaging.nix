# Canonical Dot Shell package builders for nixpkgs-style composition.
{ lib }:

pkgs:

let
  inherit (pkgs)
    buildDotnetModule
    dotnetCorePackages
    jq
    makeSetupHook
    makeWrapper
    runCommand
    stdenv
    stdenvNoCC
    symlinkJoin
    ;

  setupHook = makeSetupHook {
    name = "dotshell-module-hook";
  } ./setup-hook.sh;

  validKinds = [ "script" "binary" "hybrid" ];

  normalizeKind = kind:
    let
      lowered = lib.toLower kind;
    in
    if builtins.elem lowered validKinds then lowered
    else throw "buildDotShellPackage: kind must be one of ${lib.concatStringsSep ", " validKinds}, got '${kind}'";

  packageAttrName = pname:
    lib.replaceStrings [ "." "_" ] [ "-" "-" ] (lib.toLower pname);

  runtimeDepNames = deps: map (dep: dep.pname or dep.name or "dep") deps;

  emitPackageJson = {
    pname
    , version
    , moduleName
    , kind
    , dotshellApiVersion
    , runtimeDeps
    , requiredModules
    , license
    , homepage
    , description
  }:
    pkgs.writeText "dotpackage.json" (builtins.toJSON {
      schemaVersion = 1;
      inherit pname version moduleName kind dotshellApiVersion license homepage description;
      runtimeDeps = runtimeDepNames runtimeDeps;
      inherit requiredModules;
    });

  installRuntimeDepLinks = runtimeDeps: ''
    if [ ${toString (builtins.length runtimeDeps)} -gt 0 ]; then
      mkdir -p "$out/share/dotshell/runtime-deps"
      ${lib.concatMapStringsSep "\n" (dep: ''
        ln -sfn "${dep}" "$out/share/dotshell/runtime-deps/${dep.pname or dep.name or "dep"}"
      '') runtimeDeps}
    fi
  '';

  moduleInstallScript = {
    moduleName
    , version
    , versionedLayout
    , kind
    , pname
    , packageJson
    , runtimeDeps
    , extraInstall ? ""
  }:
    let
      dest =
        if versionedLayout then
          "$out/share/dotshell/Modules/${moduleName}/${version}"
        else
          "$out/share/dotshell/Modules/${moduleName}";
    in
    ''
      dest="${dest}"
      mkdir -p "$dest" "$out/share/dotshell" "$out/share/doc/dotshell/${moduleName}"

      copy_if_exists() {
        local candidate="$1"
        if [ -e "$candidate" ]; then
          cp -R "$candidate" "$dest/"
        fi
      }

      if [ -d "./${moduleName}" ] && [ -f "./${moduleName}/${moduleName}.dsd" -o -f "./${moduleName}/${moduleName}.psd1" ]; then
        cp -R "./${moduleName}/." "$dest/"
      else
        copy_if_exists "./${moduleName}.dsd"
        copy_if_exists "./${moduleName}.psd1"
        copy_if_exists "./${moduleName}.dsm"
        copy_if_exists "./${moduleName}.psm1"
        copy_if_exists "./${moduleName}.dll"
        for extra in ./*.ds ./*.ps1 ./*.ps1xml ./Formats ./Types; do
          copy_if_exists "$extra"
        done
      fi

      ${extraInstall}

      if [ ! -f "$dest/${moduleName}.dsd" ] && [ ! -f "$dest/${moduleName}.psd1" ]; then
        echo "Dot Shell package ${pname}: missing ${moduleName}.dsd or ${moduleName}.psd1 in $dest" >&2
        exit 1
      fi

      cp ${packageJson} "$out/share/dotshell/package.json"
      cp ${packageJson} "$dest/dotpackage.json"

      if [ -d ./docs ]; then
        cp -R ./docs/. "$out/share/doc/dotshell/${moduleName}/"
      fi
      if [ -d ./docsets ]; then
        mkdir -p "$out/share/dotshell/docsets"
        cp -R ./docsets/. "$out/share/dotshell/docsets/"
      fi

      ${installRuntimeDepLinks runtimeDeps}
    '';

  checkScript = { moduleName, kind }: ''
    moduleRoot=""
    if [ -d "$out/share/dotshell/Modules/${moduleName}" ]; then
      moduleRoot="$out/share/dotshell/Modules/${moduleName}"
      if [ ! -f "$moduleRoot/${moduleName}.dsd" ] && [ ! -f "$moduleRoot/${moduleName}.psd1" ]; then
        versioned=$(find "$moduleRoot" -mindepth 1 -maxdepth 1 -type d | head -n 1 || true)
        if [ -n "$versioned" ]; then
          moduleRoot="$versioned"
        fi
      fi
    fi

    if [ -z "$moduleRoot" ] || [ ! -d "$moduleRoot" ]; then
      echo "checkPhase: module directory for ${moduleName} was not installed" >&2
      exit 1
    fi

    manifest=""
    if [ -f "$moduleRoot/${moduleName}.dsd" ]; then
      manifest="$moduleRoot/${moduleName}.dsd"
    elif [ -f "$moduleRoot/${moduleName}.psd1" ]; then
      manifest="$moduleRoot/${moduleName}.psd1"
    else
      echo "checkPhase: missing manifest ${moduleName}.dsd" >&2
      exit 1
    fi

    grep -q "ModuleVersion" "$manifest"
    grep -q "RootModule" "$manifest"

    if [ "${kind}" = "script" ] || [ "${kind}" = "hybrid" ]; then
      if [ ! -f "$moduleRoot/${moduleName}.dsm" ] && [ ! -f "$moduleRoot/${moduleName}.psm1" ] && [ "${kind}" = "script" ]; then
        echo "checkPhase: script package ${moduleName} is missing ${moduleName}.dsm" >&2
        exit 1
      fi
    fi

    if [ "${kind}" = "binary" ] || [ "${kind}" = "hybrid" ]; then
      if [ ! -f "$moduleRoot/${moduleName}.dll" ]; then
        echo "checkPhase: ${kind} package ${moduleName} is missing ${moduleName}.dll" >&2
        exit 1
      fi
    fi

    if [ -f "$out/share/dotshell/package.json" ]; then
      ${jq}/bin/jq -e '.schemaVersion and .pname and .moduleName and .kind' "$out/share/dotshell/package.json" >/dev/null
    fi
  '';

  pesterCheckScript = { moduleName, dotshell }: ''
    if [ -d ./Tests ] || [ -d ./tests ]; then
      testDir="./Tests"
      if [ ! -d "$testDir" ]; then
        testDir="./tests"
      fi
      export DOTSHELL_MODULE_PATH="$out/share/dotshell/Modules''${DOTSHELL_MODULE_PATH:+:$DOTSHELL_MODULE_PATH}"
      if [ -x "${dotshell}/bin/dotsh" ]; then
        ${dotshell}/bin/dotsh -NoLogo -NoProfile -Command "if (Get-Module -ListAvailable Pester) { Invoke-Pester -Path '$testDir' -CI; if (-not $?) { exit 1 } } else { Write-Host 'Pester is unavailable; skipped module tests for ${moduleName}' }"
      fi
    fi
  '';

  passthruFor = {
    moduleName
    , kind
    , runtimeDeps
    , dotshellDependencies
    , extra ? { }
  }:
    {
      dotshellModuleName = moduleName;
      dotshellPackage = true;
      dotshellKind = kind;
      inherit runtimeDeps;
      inherit dotshellDependencies;
      propagatedDotShellPackages = dotshellDependencies;
    } // extra;

  collectClosure = packages:
    let
      visit = seen: pkg:
        let
          key = pkg.drvPath or pkg.outPath or (toString pkg);
        in
        if builtins.elem key seen then
          { inherit seen; packages = [ ]; runtimeDeps = [ ]; }
        else
          let
            nextSeen = seen ++ [ key ];
            children = pkg.dotshellDependencies or pkg.propagatedDotShellPackages or [ ];
            childResults = map (visit nextSeen) children;
            mergedSeen = lib.foldl (acc: result: acc ++ result.seen) nextSeen childResults;
          in
          {
            seen = mergedSeen;
            packages = [ pkg ] ++ lib.concatMap (result: result.packages) childResults;
            runtimeDeps = (pkg.runtimeDeps or [ ]) ++ lib.concatMap (result: result.runtimeDeps) childResults;
          };
      results = map (visit [ ]) packages;
    in
    {
      packages = lib.unique (lib.concatMap (result: result.packages) results);
      runtimeDeps = lib.unique (lib.concatMap (result: result.runtimeDeps) results);
    };

  mkWithPackages = dotshell: packageSet: selector:
    let
      selected =
        if lib.isFunction selector then selector packageSet
        else selector;
      closure = collectClosure selected;
      modulePath = lib.concatMapStringsSep ":" (pkg: "${pkg}/share/dotshell/Modules") closure.packages;
      runtimePath = lib.makeBinPath closure.runtimeDeps;
      packageBins = lib.makeBinPath closure.packages;
    in
    runCommand "dotshell-with-packages-${dotshell.version or "env"}"
      {
        nativeBuildInputs = [ makeWrapper ];
        passthru = (dotshell.passthru or { }) // {
          unwrapped = dotshell;
          withPackages = mkWithPackages dotshell packageSet;
          packages = closure.packages;
        };
        meta = dotshell.meta or { };
      }
      ''
        mkdir -p "$out/bin" "$out/share/dotshell"
        ln -s "${dotshell}/share/dotshell/Modules" "$out/share/dotshell/Modules"
        makeWrapper "${dotshell}/bin/dotsh" "$out/bin/dotsh" \
          --prefix DOTSHELL_MODULE_PATH : "${modulePath}:${dotshell}/share/dotshell/Modules" \
          --prefix PATH : "${lib.concatStringsSep ":" (lib.filter (s: s != "") [ runtimePath packageBins ])}"
        if [ -x "${dotshell}/bin/dotshell-editor" ]; then
          ln -s "${dotshell}/bin/dotshell-editor" "$out/bin/dotshell-editor"
        fi
      '';

  buildScriptPackage = args:
    let
      kind = "script";
      pname = args.pname;
      version = args.version;
      moduleName = args.moduleName or pname;
      src = args.src;
      runtimeDeps = args.runtimeDeps or [ ];
      dotshellDependencies = args.dotshellDependencies or args.propagatedDotShellPackages or [ ];
      versionedLayout = args.versionedLayout or false;
      dotshellApiVersion = args.dotshellApiVersion or "1.0";
      doCheck = args.doCheck or false;
      meta = args.meta or { };
      packageJson = emitPackageJson {
        inherit pname version moduleName kind dotshellApiVersion runtimeDeps;
        requiredModules = args.requiredModules or (map (dep: dep.dotshellModuleName or dep.pname or dep.name) dotshellDependencies);
        license = args.license or (meta.license.spdxId or "MIT");
        homepage = args.homepage or (meta.homepage or "");
        description = args.description or (meta.description or "Dot Shell package ${pname}");
      };
    in
    stdenvNoCC.mkDerivation ({
      inherit pname version src doCheck;
      nativeBuildInputs = [ setupHook ] ++ (args.nativeBuildInputs or [ ]);
      propagatedBuildInputs = runtimeDeps ++ dotshellDependencies ++ (args.propagatedBuildInputs or [ ]);
      dontBuild = true;
      installPhase = ''
        runHook preInstall
        ${moduleInstallScript {
          inherit moduleName version versionedLayout kind pname packageJson runtimeDeps;
        }}
        runHook postInstall
      '';
      doInstallCheck = true;
      installCheckPhase = ''
        runHook preInstallCheck
        ${checkScript { inherit moduleName kind; }}
        ${lib.optionalString doCheck (pesterCheckScript { inherit moduleName; dotshell = args.dotshell or pkgs.dotshell or ""; })}
        runHook postInstallCheck
      '';
      passthru = passthruFor {
        inherit moduleName kind runtimeDeps dotshellDependencies;
      };
      meta = {
        description = "Dot Shell script package ${pname}";
        platforms = lib.platforms.linux;
      } // meta;
    } // (removeAttrs args [
      "pname" "version" "src" "kind" "moduleName" "runtimeDeps" "dotshellDependencies"
      "propagatedDotShellPackages" "versionedLayout" "dotshellApiVersion" "doCheck" "meta"
      "requiredModules" "license" "homepage" "description" "nativeBuildInputs"
      "propagatedBuildInputs" "dotshell" "projectFile" "nugetDeps" "dotnetFlags"
      "extraInstall" "cliEntrypoints"
    ]));

  findDotShellSdk = dotshell: ''
    sdkDll=$(find "${dotshell}" -name 'System.Management.Automation.dll' | head -n 1 || true)
    if [ -z "$sdkDll" ]; then
      echo "Unable to locate System.Management.Automation.dll under ${dotshell}" >&2
      exit 1
    fi
    export DotShellSdkDir="$(dirname "$sdkDll")"
  '';

  buildBinaryLikePackage = args:
    let
      kind = normalizeKind args.kind;
      pname = args.pname;
      version = args.version;
      moduleName = args.moduleName or pname;
      src = args.src;
      runtimeDeps = args.runtimeDeps or [ ];
      dotshellDependencies = args.dotshellDependencies or args.propagatedDotShellPackages or [ ];
      versionedLayout = args.versionedLayout or false;
      dotshellApiVersion = args.dotshellApiVersion or "1.0";
      doCheck = args.doCheck or false;
      meta = args.meta or { };
      dotshell = args.dotshell or pkgs.dotshell or null;
      nugetDeps = args.nugetDeps or [ ];
      projectFile = args.projectFile or "${moduleName}.csproj";
      packageJson = emitPackageJson {
        inherit pname version moduleName kind dotshellApiVersion runtimeDeps;
        requiredModules = args.requiredModules or (map (dep: dep.dotshellModuleName or dep.pname or dep.name) dotshellDependencies);
        license = args.license or (meta.license.spdxId or "MIT");
        homepage = args.homepage or (meta.homepage or "");
        description = args.description or (meta.description or "Dot Shell package ${pname}");
      };
      compiled = buildDotnetModule {
        inherit pname version src nugetDeps projectFile doCheck;
        dotnet-sdk = args.dotnet-sdk or dotnetCorePackages.sdk_11_0;
        dotnet-runtime = args.dotnet-runtime or dotnetCorePackages.runtime_11_0;
        executables = [ ];
        dontDotnetFixup = true;
        nativeBuildInputs = [ setupHook ];
        buildInputs = lib.optional (dotshell != null) dotshell;
        dotnetFlags = (args.dotnetFlags or [ ]) ++ lib.optional (dotshell != null) "-p:DotShellSdkDir=${dotshell}/lib/dotshell-sdk";
        preBuild = lib.optionalString (dotshell != null) (findDotShellSdk dotshell);
        postInstall = ''
          mkdir -p "$out/lib/dotshell-modules"
          dll=$(find "$out" -name '${moduleName}.dll' | head -n 1 || true)
          if [ -z "$dll" ]; then
            dll=$(find "$out" -name '*.dll' | grep -v System.Management.Automation | head -n 1 || true)
          fi
          if [ -n "$dll" ]; then
            cp "$dll" "$out/lib/dotshell-modules/${moduleName}.dll"
          fi
        '';
      };
    in
    stdenv.mkDerivation {
      inherit pname version src doCheck;
      nativeBuildInputs = [ setupHook makeWrapper ];
      propagatedBuildInputs = runtimeDeps ++ dotshellDependencies;
      buildInputs = [ compiled ];
      dontBuild = true;
      installPhase = ''
        runHook preInstall
        ${moduleInstallScript {
          inherit moduleName version versionedLayout kind pname packageJson runtimeDeps;
          extraInstall = ''
            if [ -f "${compiled}/lib/dotshell-modules/${moduleName}.dll" ]; then
              cp "${compiled}/lib/dotshell-modules/${moduleName}.dll" "$dest/${moduleName}.dll"
            fi
            if [ -d "${compiled}/bin" ]; then
              mkdir -p "$out/bin"
              for exe in "${compiled}/bin/"*; do
                if [ -e "$exe" ]; then
                  makeWrapper "$exe" "$out/bin/$(basename "$exe")" \
                    --prefix PATH : "${lib.makeBinPath runtimeDeps}"
                fi
              done
            fi
          '';
        }}
        runHook postInstall
      '';
      doInstallCheck = true;
      installCheckPhase = ''
        runHook preInstallCheck
        ${checkScript { inherit moduleName kind; }}
        ${lib.optionalString doCheck (pesterCheckScript { inherit moduleName; dotshell = if dotshell == null then "" else dotshell; })}
        runHook postInstallCheck
      '';
      passthru = passthruFor {
        inherit moduleName kind runtimeDeps dotshellDependencies;
        extra = {
          fetch-deps = compiled.fetch-deps or null;
          inherit compiled;
        };
      };
      meta = {
        description = "Dot Shell ${kind} package ${pname}";
        platforms = lib.platforms.linux;
      } // meta;
    };

  buildDotShellPackage = args:
    let
      kind = normalizeKind (args.kind or "script");
    in
    if kind == "script" then
      buildScriptPackage (args // { inherit kind; })
    else
      buildBinaryLikePackage (args // { inherit kind; });

  mkDotScriptModule =
    { name
    , src
    , version ? "1.0.0"
    , meta ? { }
    }:
    buildDotShellPackage {
      pname = name;
      moduleName = name;
      inherit src version meta;
      kind = "script";
    };

  dotshellPackages = lib.makeScope pkgs.newScope (self: {
    inherit buildDotShellPackage mkDotScriptModule setupHook;
    dotshell = pkgs.dotshell or null;
    hello-dotscript = self.callPackage ../examples/packages/hello-dotscript/package.nix { };
    hello-csharp = self.callPackage ../examples/packages/hello-csharp/package.nix {
      dotshell = pkgs.dotshell or null;
    };
  });
in
{
  inherit
    setupHook
    buildDotShellPackage
    mkDotScriptModule
    dotshellPackages
    mkWithPackages
    collectClosure
    packageAttrName
    ;
}
