# Building with Nix

The flake builds Dot Shell for NixOS Linux systems only: `x86_64-linux` and `aarch64-linux`.

## Layout

- `nix/libpsl-native.nix` builds `src/libpsl-native` with CMake and Ninja when those sources are present
- `nix/dotshell.nix` publishes `src/powershell-unix/powershell-unix.csproj` with `buildDotnetModule`
- `nix/packaging.nix` defines `buildDotShellPackage`, `dotshellPackages`, and the module setup hook
- The SDK and runtime are `dotnetCorePackages.sdk_11_0` and `runtime_11_0`, matching `global.json`
- NuGet inputs are pinned in `nix/deps.json`

## Update dependency hashes

Restore the shell and bundled modules into a fresh NuGet cache using the configured PowerShell feed. Then run the hash generator.

~~~sh
export NUGET_PACKAGES="$(mktemp -d)"
dotnet restore src/powershell-unix/powershell-unix.csproj -p:ReleaseTag=7.7.1
dotnet restore src/Modules/PSGalleryModules.csproj
python3 tools/update-dotshell-deps.py "$NUGET_PACKAGES" nix/deps.json
~~~

Review the generated hashes and run nix flake check and nix build .#dotshell.

## Wrapper

The installed `$out/bin/dotsh` is wrapped with:

- `DOTNET_ROOT`
- `DOTSHELL_MODULE_PATH` pointing at `$out/share/dotshell/Modules`
- `DOTNET_CLI_TELEMETRY_OPTOUT=1`

`passthru.shellPath` is `/bin/dotsh`.

## Caches

Hydra or Harmonia can cache `packages.<system>.dotshell` and the documentation check. Rebuilds reuse the Nix store and `flake.lock`; they do not rewrite the lock file unless `Update-DotLock` or `nix flake update` is run explicitly.
