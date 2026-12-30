# Dot Shell packaging

Dot Shell packages are nixpkgs derivations. Each package installs a module into the Nix store, participates in `DOTSHELL_MODULE_PATH` discovery, and composes through NixOS, Home Manager, overlays, and binary caches.

NuGet and the PowerShell Gallery are outside this model. Runtime modules come from Nix: locked inputs, content-addressed store paths, and declarative `programs.dotshell.packages`.

## Architecture

A Dot Shell package is a Nix derivation with:

- A standard store layout under `$out/share/dotshell/Modules/<ModuleName>/`
- A `.dsd` (or `.psd1`) manifest and a root module (`.dsm`, `.dll`, or both)
- Optional `package.json` metadata emitted by `buildDotShellPackage`
- `passthru` fields that mark the derivation as a Dot Shell package
- A setup hook that extends `DOTSHELL_MODULE_PATH` when the package enters `buildInputs` or a dev shell

`lib.mkDotScriptModule` remains available and now wraps `buildDotShellPackage` for script modules.

## Quick start

Scaffold, validate, and build:

```powershell
New-DotPackage -Name HelloWorld -Path ./packages -Kind Script -Version 0.1.0
Test-DotPackage -Path ./packages/HelloWorld
```

```sh
nix build
./result/share/dotshell/Modules/HelloWorld/HelloWorld.dsd
```

Compose the package into a shell:

```nix
dotshell.withPackages (ps: [ ps.hello-dotscript ])
```

Or declare it on NixOS:

```nix
programs.dotshell = {
  enable = true;
  packages = ps: [ ps.hello-dotscript ];
};
```

## Next steps

- [Package format specification](package-format-spec.md)
- [Builder reference](builder-reference.md)
- [Deploying to nixpkgs, overlays, Hydra, and Harmonia](deploying-to-nixpkgs.md)
- [Migrating from NuGet and PowerShell Gallery](migrating-from-nuget.md)
