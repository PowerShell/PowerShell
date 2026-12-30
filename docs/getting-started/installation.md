# Installation

Dot Shell is packaged for NixOS. Use the flake, the NixOS module, or Home Manager on NixOS.

## NixOS module (recommended)

Add the flake input and enable the system module:

```nix
{
  inputs.dotshell.url = "github:joseph-redmond/PowerShell";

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
            systemProfile = ''
              Write-Host "Welcome to Dot Shell"
            '';
          };
        }
      ];
    };
  };
}
```

Rebuild with `sudo nixos-rebuild switch --flake .#host`.

## Home Manager on NixOS

```nix
{
  imports = [ inputs.dotshell.homeManagerModules.default ];

  programs.dotshell = {
    enable = true;
    profile = ''
      Set-Alias ll Get-ChildItem
    '';
  };
}
```

Home Manager writes `~/.config/dotshell/profile.ds` and keeps user data in the XDG directories.

## Flake package

```sh
nix build .#dotshell
./result/bin/dotsh --version
```

Supported systems are `x86_64-linux` and `aarch64-linux`.

## Build from source

On a NixOS development shell:

```sh
nix develop
pwsh -NoLogo -Command 'Import-Module ./build.psm1; Start-PSBuild -UseNuGetOrg -Restore'
./src/powershell-unix/bin/Debug/net11.0/linux-x64/publish/dotsh
```
