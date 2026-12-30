# Architecture

Dot Shell keeps the PowerShell engine and rebrands the user-facing surface for NixOS.

## Boundaries

- **Console host**: `dotsh`, banner, help, profiles, `.ds` execution
- **Engine**: `System.Management.Automation` remains the compatibility API
- **DotScript files**: `.ds` / `.dsm` / `.dsd` with legacy `.ps1` / `.psm1` / `.psd1`
- **Paths**: XDG `dotshell` directories plus NixOS module discovery
- **DotShell.Nix**: cmdlets over a mockable `INixCommandRunner`
- **DotShell.Deploy**: fleet deploy, magic rollback, keys, and provisioning over `INixCommandRunner`, `ISshCommandRunner`, and `IProcessRunner`
- **DotShell.Docs**: Dash/Zeal discovery, SQLite search, HTML rendering, and site scraping behind injectable ports
- **DotShell.Edit**: editor, formatter, and search cmdlets over a mockable `IEditorProcessRunner`
- **DotShell.Org**: Org-mode parser, agenda, capture, clocking, Babel, tangle, and export over mockable `IBabelExecutor`, `IOrgClock`, and `IOrgFileStore`
- **Editor**: Nix-wrapped Neovim (`dotshell-editor`) with Treesitter, LSP, Telescope, conform, Neo-tree, and nvim-orgmode
- **DotShell.Archive**: WARC, media, livestream, and disc cmdlets over mockable HTTP and tool ports
- **Packaging**: Nix flake, `buildDotShellPackage`, `dotshell.withPackages`, `programs.dotshell`, Home Manager on NixOS

## Removed Microsoft runtime pieces

- Application Insights telemetry and `telemetry.uuid`
- Bundled PowerShell Gallery / NuGet client modules

## Tests

```sh
Import-Module ./build.psm1
Start-PSBuild -UseNuGetOrg -Restore
Start-PSxUnit
Start-PSPester -Path ./test/powershell/engine/Basic/DotShellRebrand.Tests.ps1
Start-PSPester -Path ./test/powershell/Modules/DotShell.Nix/DotShell.Nix.Tests.ps1
Start-PSPester -Path ./test/powershell/Modules/DotShell.Deploy/DotShell.Deploy.Tests.ps1
Start-PSPester -Path ./test/powershell/Modules/DotShell.Docs/DotShell.Docs.Tests.ps1
Start-PSPester -Path ./test/powershell/Modules/DotShell.Edit/DotShell.Edit.Tests.ps1
Start-PSPester -Path ./test/powershell/Modules/DotShell.Org/DotShell.Org.Tests.ps1
Start-PSPester -Path ./test/powershell/Modules/DotShell.Archive/DotShell.Archive.Tests.ps1
mkdocs build --strict
```

`DotShell.Nix` unit tests inject a fake `INixCommandRunner` and do not need a live Nix daemon. `DotShell.Deploy` unit tests inject fake Nix, SSH, and process runners. `DotShell.Docs` unit tests use temp SQLite fixtures and fake HTTP clients with zero network calls. `DotShell.Edit` unit tests inject a fake `IEditorProcessRunner`. `DotShell.Archive` unit tests inject fake HTTP clients and tool runners. `DotShell.Org` unit tests inject a fake `IBabelExecutor` and a frozen clock.

## Contributing

Keep user-facing names on the Dot Shell / DotScript surface. Do not rename `System.Management.Automation`. Put new Nix CLI calls behind `INixCommandRunner`. Prefer declarative NixOS modules over imperative installs.
