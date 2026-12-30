# Dot Shell

Dot Shell is a NixOS-native shell built on the PowerShell engine. Its executable is `dotsh` and its scripting language is DotScript. Existing PowerShell scripts and binary modules remain supported.

## Install

On NixOS, add this flake as an input and import its module.

```nix
{
  inputs.dotshell.url = "github:joseph-redmond/DotShell";

  outputs = { nixpkgs, dotshell, ... }: {
    nixosConfigurations.host = nixpkgs.lib.nixosSystem {
      system = "x86_64-linux";
      modules = [
        dotshell.nixosModules.default
        {
          nixpkgs.overlays = [ dotshell.overlays.default ];
          programs.dotshell = {
            enable = true;
            defaultShell = true;
            packages = ps: [ ps.hello-dotscript ];
            systemProfile = "Write-Host \"Welcome to Dot Shell\"";
          };
        }
      ];
    };
  };
}
```

Use the URL of your checkout or fork for the input. `defaultShell` registers `dotsh` as a permissible login shell. Select it per user with `users.users.<name>.shell = pkgs.dotshell;`.

Home Manager can import `dotshell.homeManagerModules.default` and set `programs.dotshell.enable = true`.

```sh
nix build .#dotshell
./result/bin/dotsh --version
```

## Use

```powershell
Get-ChildItem
Find-DotPackage hello
Enter-DotEnv .
Exit-DotEnv
Get-DotOrgAgenda -Today
```

Run scripts with `dotsh -File ./hello.ds`. DotScript uses `.ds`, `.dsm`, and `.dsd` files and also loads their PowerShell equivalents. Profiles live in `/etc/dotshell` and `$XDG_CONFIG_HOME/dotshell`. Interactive history is stored under `$XDG_STATE_HOME/dotshell`.

Built-in modules cover Nix, fleet deployment, offline documentation, editing, archiving, and Org-mode. NixOS and Home Manager options control optional integrations. Imperative installs can be disabled through the module options.

## Develop

```sh
nix develop
bash tools/dotshell-build.sh
src/powershell-unix/bin/dotshell-publish/dotsh -NoProfile -Command 'Get-Command Find-DotPackage'
nix flake check
```

The source build uses the configured PowerShell NuGet feed for build dependencies and bundled module artifacts. The Nix build uses pinned hashes in `nix/deps.json`.

To refresh hashes, restore the shell and `src/Modules/PSGalleryModules.csproj` into a fresh `NUGET_PACKAGES` directory, then run `python3 tools/update-dotshell-deps.py "$NUGET_PACKAGES" nix/deps.json`. Review the changes before committing.

See [the documentation](docs/index.md) for packaging, configuration, and module reference material.
