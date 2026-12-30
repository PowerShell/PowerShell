# Building with Nix

The flake builds Dot Shell for NixOS Linux systems only: `x86_64-linux` and `aarch64-linux`.

## Layout

- `nix/libpsl-native.nix` builds `src/libpsl-native` with CMake and Ninja when those sources are present
- `nix/dotshell.nix` publishes `src/powershell-unix/powershell-unix.csproj` with `buildDotnetModule`
- `nix/packaging.nix` defines `buildDotShellPackage`, `dotshellPackages`, and the module setup hook
- The SDK and runtime are `dotnetCorePackages.sdk_11_0` and `runtime_11_0`, matching `global.json`
- NuGet inputs are pinned in `nix/deps.json`

## Update `deps.json`

```sh
nix build .#dotshell.fetch-deps
# or, from a checkout with the package attr:
# $(nix build .#dotshell --print-out-paths)  # after wiring fetch-deps
```

`passthru.fetch-deps` is attached to the `dotshell` package so maintainers can regenerate `nix/deps.json` after NuGet dependency changes.

## Wrapper

The installed `$out/bin/dotsh` is wrapped with:

- `DOTNET_ROOT`
- `DOTSHELL_MODULE_PATH` pointing at `$out/share/dotshell/Modules`
- `DOTNET_CLI_TELEMETRY_OPTOUT=1`

`passthru.shellPath` is `/bin/dotsh`.

## Caches

Hydra or Harmonia can cache `packages.<system>.dotshell` and the documentation check. Rebuilds reuse the Nix store and `flake.lock`; they do not rewrite the lock file unless `Update-DotLock` or `nix flake update` is run explicitly.
