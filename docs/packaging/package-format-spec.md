# Dot Shell package format specification

This document is the normative layout for Dot Shell packages built for NixOS and nixpkgs.

## Store directory layout

Every `buildDotShellPackage` derivation MUST install:

```text
$out/share/dotshell/Modules/<ModuleName>/
```

A versioned subdirectory is OPTIONAL:

```text
$out/share/dotshell/Modules/<ModuleName>/<Version>/
```

The unversioned layout matches Dot Shell auto-discovery:

- `DOTSHELL_MODULE_PATH`
- `/run/current-system/sw/share/dotshell/Modules`
- `$out/share/dotshell/Modules` on the `dotshell` package itself

NixOS sets `environment.pathsToLink = [ "/share/dotshell/Modules" ]` so system packages merge into the current system profile.

### Required files

Inside the module directory:

| File | Required | Role |
| --- | --- | --- |
| `<ModuleName>.dsd` | Yes, unless a `.psd1` compatibility manifest is present | DotScript module manifest |
| `<ModuleName>.psd1` | Compatibility alternative to `.dsd` | Legacy manifest |
| `<ModuleName>.dsm` | Required for `script` packages | DotScript root module |
| `<ModuleName>.dll` | Required for `binary` packages | Compiled cmdlet assembly |
| Both `.dsm` and `.dll` | Required for `hybrid` packages | Script wrapper plus compiled cmdlets |

The module directory name MUST match the manifest base name.

### Optional files

| Path | Role |
| --- | --- |
| `$out/share/dotshell/package.json` | Builder-emitted package metadata (`dotpackage.json` schema) |
| `$out/share/dotshell/Modules/<ModuleName>/dotpackage.json` | Copy of the same metadata beside the module |
| `$out/share/dotshell/docsets/<ModuleName>.docset` | Bundled documentation set |
| `$out/share/doc/dotshell/<ModuleName>/` | Bundled documentation files |
| `$out/bin/` | Wrapper scripts for standalone CLI entrypoints |
| `$out/share/dotshell/runtime-deps/` | Symlinks to `runtimeDeps` packages |

## `.dsd` manifest schema

The manifest is a PowerShell data hashtable. Required fields:

| Field | Meaning |
| --- | --- |
| `ModuleVersion` | Package version string |
| `RootModule` | `.dsm`, `.psm1`, or `.dll` loaded by the engine |
| `FunctionsToExport` and/or `CmdletsToExport` | Public command surface |
| `CompatibleDotShellVersion` | Minimum Dot Shell API version |

Optional `PrivateData.DotShell` keys:

| Key | Meaning |
| --- | --- |
| `RuntimeDeps` | Names of Nix runtime programs the module expects on `PATH` |
| `RequiredDotShellModules` | Other Dot Shell module names that must be composed with this package |

`PowerShellVersion` and `CompatiblePSEditions` remain valid compatibility fields.

## `package.json` schema

`buildDotShellPackage` writes `$out/share/dotshell/package.json`:

```json
{
  "schemaVersion": 1,
  "pname": "hello-dotscript",
  "version": "1.0.0",
  "moduleName": "HelloDotscript",
  "kind": "script",
  "dotshellApiVersion": "1.0",
  "runtimeDeps": [],
  "requiredModules": [],
  "license": "MIT",
  "homepage": "https://github.com/joseph-redmond/PowerShell",
  "description": "Example pure DotScript package for Dot Shell"
}
```

| Field | Type | Meaning |
| --- | --- | --- |
| `schemaVersion` | integer | Currently `1` |
| `pname` | string | nixpkgs package name |
| `version` | string | Package version |
| `moduleName` | string | Module directory and manifest base name |
| `kind` | `script` \| `binary` \| `hybrid` | Package kind |
| `dotshellApiVersion` | string | Dot Shell packaging API |
| `runtimeDeps` | string array | Runtime program names |
| `requiredModules` | string array | Transitive Dot Shell module names |
| `license` | string | SPDX or short license id |
| `homepage` | string | Project URL |
| `description` | string | Short summary |

## Versioning and API compatibility

- `version` on the derivation and `ModuleVersion` in the manifest SHOULD match.
- `dotshellApiVersion` describes the packaging contract. This specification is API `1.0`.
- `CompatibleDotShellVersion` describes the runtime API the module needs.
- Unversioned module directories are the default so existing discovery continues to load `<Modules>/<ModuleName>/<ModuleName>.dsd`.

## `passthru` contract

Every Dot Shell package derivation MUST set:

| Attribute | Value |
| --- | --- |
| `passthru.dotshellPackage` | `true` |
| `passthru.dotshellModuleName` | Module name string |
| `passthru.dotshellKind` | `script`, `binary`, or `hybrid` |
| `passthru.runtimeDeps` | List of Nix packages |
| `passthru.dotshellDependencies` | List of Dot Shell packages |
| `passthru.propagatedDotShellPackages` | Same list as `dotshellDependencies` |

Binary and hybrid packages also expose `passthru.fetch-deps` from `buildDotnetModule`.

## Setup hook

`nix/setup-hook.sh` is attached to every Dot Shell package. When the package is added to `buildInputs`, `propagatedBuildInputs`, or a `devShell`:

1. `$1/share/dotshell/Modules` is added to `DOTSHELL_MODULE_PATH`
2. Each `runtimeDeps` `bin/` directory linked under `$out/share/dotshell/runtime-deps` is added to `PATH`

The hook is idempotent with respect to search-path helpers and is safe to load more than once.

## Transitive dependencies

`dotshellDependencies` (alias `propagatedDotShellPackages`) lists other Dot Shell packages. The builder places them in `propagatedBuildInputs`. `dotshell.withPackages` and `programs.dotshell.packages` walk this list and include the full closure on `DOTSHELL_MODULE_PATH`.

## `runtimeDeps`

`runtimeDeps` is a list of Nix packages such as `pkgs.jq` or `pkgs.curl`. Their `bin/` directories are made available to the module at runtime, recorded in `package.json`, and stored on `passthru.runtimeDeps`. NixOS and Home Manager also install these packages with the selected Dot Shell packages.
