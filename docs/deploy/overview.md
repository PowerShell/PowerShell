# DotDeploy overview

`DotShell.Deploy` is the built-in fleet control plane for NixOS. It combines:

- Colmena-style node metadata, tags, parallel SSH, and out-of-store keys
- deploy-rs magic rollback, auto-rollback, profiles, and canary deploys
- nixos-anywhere remote provisioning (`kexec`, disko, extra files, `nixos-install`)

The flake library lives in `nix/deploy-lib.nix` and is exported as `lib.dotDeploy`, `lib.activate.nixos`, `lib.activate.custom`, and `lib.fromColmena`.

## Cmdlets

| Cmdlet | Role |
| --- | --- |
| `Get-DotFleetNode` | Evaluate `.#dotDeploy` once and emit `DotFleetNode` objects |
| `Build-DotFleet` | Build profile closures locally or on the target |
| `Invoke-DotFleetCommand` | Parallel SSH with structured `DotExecResult` |
| `Upload-DotFleetKey` | Upload runtime secrets over SSH stdin |
| `Deploy-DotFleet` / `Publish-DotFleet` | Copy, activate, confirm, and roll back |
| `Undo-DotFleetDeployment` | Manual generation rollback |
| `Install-DotFleetNode` | Provision a machine over SSH |

All Nix and SSH calls go through `INixCommandRunner`, `ISshCommandRunner`, and `IProcessRunner`, so unit tests never need live hosts.

## Safety defaults

- `nix eval`, `nix build`, and `nix copy` pass `--no-update-lock-file`
- `require-sigs` is never disabled
- Secrets never appear in process arguments or `/nix/store`
- `Install-DotFleetNode` uses `ConfirmImpact = High` and supports `-WhatIf`
- Local deploys stay disabled unless `allowLocalDeployment` is true

See [flake schema](flake-schema.md), [fleet deployments](fleet-deployments.md), [magic rollback](magic-rollback.md), and [provisioning](provisioning.md).
