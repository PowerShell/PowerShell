# Deploying Dot Shell packages

Dot Shell packages use the same nixpkgs conventions as other language ecosystems: `callPackage`, `meta`, overlays, and binary caches.

## Upstream nixpkgs

To propose a package for upstream nixpkgs:

1. Add `pkgs/by-name/he/hello-dotscript/package.nix` (or the matching `by-name` shard) using `buildDotShellPackage`.
2. Keep the expression `callPackage`-ready: `{ lib, buildDotShellPackage, ... }:`.
3. Fill `meta` with `description`, `license`, `homepage`, `maintainers`, and `platforms`.
4. Prefer `nixpkgs` fetchers (`fetchFromGitHub`, `fetchPypi` is not used) and pinned hashes.
5. Enable `doCheck = true` when the source tree contains Pester tests.
6. If the language set is collected in one place, follow a `pkgs/top-level/dotshell-packages.nix` scope that calls `buildDotShellPackage` for each member, analogous to `vim-plugins.nix` or Python package sets.

Example `package.nix`:

```nix
{ lib
, buildDotShellPackage
, fetchFromGitHub
}:

buildDotShellPackage rec {
  pname = "hello-dotscript";
  moduleName = "HelloDotscript";
  version = "1.0.0";
  kind = "script";

  src = fetchFromGitHub {
    owner = "example";
    repo = "hello-dotscript";
    rev = "v${version}";
    hash = "sha256-AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=";
  };

  meta = {
    description = "Example DotScript greeting module";
    homepage = "https://github.com/example/hello-dotscript";
    license = lib.licenses.mit;
    maintainers = [ ];
    platforms = lib.platforms.linux;
  };
}
```

`buildDotShellPackage` must be in scope. In a nixpkgs tree that has adopted Dot Shell, export it from the top-level package set next to `dotshell`. Until then, consume it from the Dot Shell flake overlay.

Binary packages also need `nugetDeps` and a committed `deps.json`. Document the `passthru.fetch-deps` update steps in the package README or `meta`.

## Downstream nixpkgs fork or overlay flake

Apply the Dot Shell overlay and extend the package set:

```nix
{
  inputs.nixpkgs.url = "github:NixOS/nixpkgs/nixos-unstable";
  inputs.dotshell.url = "github:joseph-redmond/PowerShell";

  outputs = { nixpkgs, dotshell, ... }:
    let
      pkgs = import nixpkgs {
        system = "x86_64-linux";
        overlays = [
          dotshell.overlays.default
          (final: prev: {
            dotshellPackages = prev.dotshellPackages.overrideScope (self: super: {
              my-module = self.callPackage ./pkgs/my-module/package.nix { };
            });
          })
        ];
      };
    in
    {
      packages.x86_64-linux.default = pkgs.dotshell.withPackages (ps: [ ps.my-module ]);
    };
}
```

A personal nixpkgs fork can carry the same overlay in `overlays.default` or import `nix/packaging.nix` directly.

NixOS hosts then write:

```nix
{
  nixpkgs.overlays = [ inputs.dotshell.overlays.default ];

  programs.dotshell = {
    enable = true;
    packages = ps: [ ps.my-module ];
  };
}
```

Home Manager on NixOS uses the same `programs.dotshell.packages` option.

## Hydra and Harmonia

The Dot Shell flake exposes `hydraJobs` for `dotshell`, the example packages, and the documentation check. A Hydra jobset can evaluate:

```text
hydraJobs.x86_64-linux.dotshell
hydraJobs.x86_64-linux.hello-dotscript
hydraJobs.x86_64-linux.hello-csharp
```

Point Hydra at the flake, build for `x86_64-linux` and `aarch64-linux`, and publish outputs to a binary cache.

Harmonia (or another Nix cache such as `nix-serve` or Cachix) serves those store paths. Fleet nodes then add the cache:

```nix
nix.settings.substituters = [ "https://cache.example.org" ];
nix.settings.trusted-public-keys = [ "cache.example.org:..." ];
```

Nodes substitute prebuilt Dot Shell packages and skip local compilation. Keep `flake.lock` unchanged on the fleet; update it only when intentionally moving inputs.

## Tests for packaged modules

- `nix-build` / `nix build` with `doCheck = true` validates layout.
- `Test-DotPackage` validates a source tree or a built `$out` path.
- Hydra should build `checks.<system>.hello-dotscript` and any downstream package checks you add.
