# Remote provisioning

`Install-DotFleetNode` orchestrates the nixos-anywhere lifecycle. Disk wipes require confirmation (`ConfirmImpact = High`). Use `-WhatIf` to print the plan without contacting the target.

```powershell
$node = Get-DotFleetNode -Name web
Install-DotFleetNode -Node $node -TargetHost 192.0.2.10 -KexecUrl https://example/nixos-kexec.tar.gz
```

## Lifecycle

1. Optional kexec into a NixOS installer ramdisk when the target is not already in the installer
2. Optional hardware capture with `nixos-generate-config` or `nixos-facter`, written back to the local flake path
3. `disko` with `format,mount` (default) or `mount`
4. Upload `--extra-files` such as SSH host keys and sops/age keys into `/mnt` before first boot
5. Build or copy the system closure and run `nixos-install --no-root-passwd --root /mnt --system <storePath>`
6. Unmount and reboot, unless `-NoReboot` or `-VmTest`

`-BuildOn local|remote|auto` selects where the toplevel is built. `auto` follows the node's `buildOnTarget` flag.

Node `install` metadata supplies `diskoConfig`, `diskoMode`, `kexecUrl`, `extraFiles`, and `hardwareConfigPath` when the matching cmdlet parameters are omitted.
