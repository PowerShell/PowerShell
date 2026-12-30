# Dot Shell

Dot Shell is a NixOS-native shell and automation environment. The scripting language is **DotScript**. The interactive binary is `dotsh`.

This project is a de-Microsofted PowerShell engine rebranded for NixOS:

- Zero telemetry and no phone-home
- No NuGet or PowerShell Gallery runtime modules
- Declarative modules through NixOS and Home Manager
- Imperative Nix workflows through the built-in `DotShell.Nix` module
- Fleet deployment, magic rollback, and provisioning through `DotShell.Deploy`
- Offline Dash/Zeal docsets through the built-in `DotShell.Docs` viewer and scraper
- A bundled zero-config editor through `dotshell-editor` and `DotShell.Edit`
- Built-in web, media, livestream, and optical-disc archiving through `DotShell.Archive`
- Built-in Org-mode agenda, capture, Babel, and tangling through `DotShell.Org`
- XDG paths under `~/.config/dotshell`, `~/.local/share/dotshell`, `~/.local/state/dotshell`, and `~/.cache/dotshell`

## Why NixOS

Dot Shell treats NixOS as the primary operating system:

- System modules live in `/run/current-system/sw/share/dotshell/Modules`
- The system profile is `/etc/dotshell/profile.ds`
- User state stays in the XDG layout so impermanent root filesystems remain practical
- Hardened hosts set `programs.dotshell.nixIntegration.allowImperativeInstall = false`

## Next steps

- [Install Dot Shell on NixOS](getting-started/installation.md)
- [Start a first session](getting-started/quickstart.md)
- [Configure `programs.dotshell`](nix/nixos-integration.md)
- [Package modules for nixpkgs](packaging/index.md)
- [Read offline docsets](docs-viewer/overview.md)
- [Use the bundled editor](editor/overview.md)
- [Keep notes in Org-mode](org/index.md)
- [Deploy a fleet](deploy/overview.md)
