# `buildDotShellPackage` reference

`buildDotShellPackage` is the canonical builder for Dot Shell packages. It is exported as:

- `lib.buildDotShellPackage` from the Dot Shell flake (a function of `pkgs`)
- `pkgs.buildDotShellPackage` through `overlays.default`
- The implementation in `nix/packaging.nix`

`lib.mkDotScriptModule` remains a backward-compatible wrapper around `kind = "script"`.

## Common arguments

| Argument | Default | Meaning |
| --- | --- | --- |
| `pname` | required | nixpkgs package name |
| `version` | required | Package version |
| `src` | required | Source tree or module directory |
| `kind` | `"script"` | `script`, `binary`, or `hybrid` |
| `moduleName` | `pname` | Module directory and manifest base name |
| `dotshellDependencies` | `[ ]` | Other Dot Shell packages; alias `propagatedDotShellPackages` |
| `runtimeDeps` | `[ ]` | Nix packages whose `bin/` paths the module needs |
| `requiredModules` | derived from dependencies | Names written to `package.json` |
| `versionedLayout` | `false` | Install into `Modules/<ModuleName>/<Version>/` |
| `dotshellApiVersion` | `"1.0"` | Packaging API version written to `package.json` |
| `doCheck` | `false` | Validate the installed layout and run Pester when present |
| `meta` | `{ }` | Standard nixpkgs `meta` |
| `description`, `license`, `homepage` | from `meta` | Copied into `package.json` |

`package.nix` files SHOULD use `callPackage` style:

```nix
{ lib, buildDotShellPackage }:

buildDotShellPackage {
  pname = "hello-dotscript";
  moduleName = "HelloDotscript";
  version = "1.0.0";
  src = ./.;
  kind = "script";
}
```

## Script packages

`kind = "script"` builds with `stdenvNoCC`. The builder:

1. Copies the manifest and DotScript files into `$out/share/dotshell/Modules/<moduleName>/`
2. Writes `package.json`
3. Attaches the setup hook
4. Sets the `passthru` contract

`checkPhase` verifies the manifest, `RootModule` / `.dsm` presence, and `package.json`. When `doCheck = true` and Pester is available, tests under `Tests/` or `tests/` run through `dotsh`.

## Binary packages

`kind = "binary"` compiles a C# cmdlet assembly with `buildDotnetModule`:

| Argument | Meaning |
| --- | --- |
| `projectFile` | `.csproj` path, default `<moduleName>.csproj` |
| `nugetDeps` | `deps.json` lock file, or `[ ]` when the project has no NuGet packages |
| `dotnet-sdk` | Defaults to `dotnetCorePackages.sdk_11_0` |
| `dotnet-runtime` | Defaults to `dotnetCorePackages.runtime_11_0` |
| `dotshell` | Dot Shell package that provides `System.Management.Automation.dll` |
| `dotnetFlags` | Extra flags passed to `dotnet` |

The compiled `<moduleName>.dll` and the `.dsd` manifest install into the module directory. `passthru.fetch-deps` regenerates `nugetDeps` the same way as other nixpkgs .NET packages:

```sh
nix build .#hello-csharp.fetch-deps
./result
```

Binary projects reference the Dot Shell SDK through `$(DotShellSdkDir)`, which the builder points at `$dotshell/lib/dotshell-sdk`.

## Hybrid packages

`kind = "hybrid"` builds the C# assembly and also installs the DotScript `.dsm` wrapper. `checkPhase` requires both `<moduleName>.dll` and a manifest. Use this layout when a compiled cmdlet ships helper functions or format files.

## `doCheck` and Pester

Set `doCheck = true` to run layout validation. Pester runs only when a test directory exists and `dotsh` can load Pester. Validation failures fail the build.

## `dotshell.withPackages`

The `dotshell` package exposes `passthru.withPackages`, mirroring `python3.withPackages`:

```nix
dotshell.withPackages (ps: [
  ps.hello-dotscript
  ps.hello-csharp
])
```

The result is a wrapped `dotsh` whose `DOTSHELL_MODULE_PATH` includes:

- The base Dot Shell modules
- Every selected package
- Transitive `dotshellDependencies`

`PATH` includes each package's `runtimeDeps` and any package `bin/` wrappers.

A list of derivations is also accepted: `dotshell.withPackages [ helloDotscript ]`.

## `pkgs.dotshellPackages`

`overlays.default` adds `dotshellPackages`, a `callPackage` scope that includes `buildDotShellPackage` and the in-tree examples `hello-dotscript` and `hello-csharp`. Downstream flakes extend the set with `overrideScope`:

```nix
dotshellPackages.overrideScope (final: prev: {
  my-module = final.callPackage ./pkgs/my-module/package.nix { };
})
```

## `programs.dotshell.packages`

NixOS and Home Manager accept either a list or a selector:

```nix
programs.dotshell.packages = ps: [ ps.hello-dotscript ];
# or
programs.dotshell.packages = [ pkgs.hello-dotscript ];
```

Selected Dot Shell packages join `DOTSHELL_MODULE_PATH`. Extra non-Dot-Shell derivations still install onto the system or user profile. `programs.dotshell.modules` remains available for older module derivations.

## Flake template

```sh
nix flake init -t github:joseph-redmond/PowerShell#package
```

The template writes a script package with `package.nix`, `flake.nix`, a `.dsd` manifest, a `.dsm` module, and a starter Pester test.
