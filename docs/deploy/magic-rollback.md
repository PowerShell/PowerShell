# Magic rollback and auto-rollback

DotDeploy follows the deploy-rs safety model and keeps the watchdog independent of the original SSH session.

## Per-node sequence

1. `nix copy --to ssh-ng://user@host`
2. Upload `pre-activation` keys
3. Record `PREV_PATH` from the profile symlink
4. Arm a detached rollback watchdog
5. Activate the new profile under `activationTimeout`
6. Open a fresh SSH connection with `-o ControlPath=none` and write `confirmed`
7. Upload `post-activation` keys and restart units whose hashes changed

## Auto-rollback

If activation exits non-zero or exceeds `activationTimeout`, DotDeploy immediately restores the `PREV_PATH` profile symlink and runs `$PREV_PATH/bin/switch-to-configuration switch` (or the previous custom activate script).

## Magic rollback

For `switch` and `test`, DotDeploy generates a UUID token and uses `/run/dotdeploy/$TOKEN/` (`0700`, tmpfs on impermanent hosts).

The watchdog is started **before** activation:

```text
systemd-run --unit=dotdeploy-watchdog-$TOKEN \
  --property=CollectMode=inactive-or-failed \
  --property=KillMode=process
```

That detached unit survives `sshd`, `tailscaled`, or `nftables` teardown. Activation writes `armed`. The confirmation handshake uses a new SSH connection so a multiplexed ControlMaster socket cannot hide a broken network path. If `confirmed` is missing after `confirmTimeout`, the watchdog restores `PREV_PATH`, runs `switch-to-configuration switch`, and logs with `logger -t dotdeploy`.

`boot` and `dry-activate` skip magic rollback.

## Manual undo

```powershell
Get-DotFleetNode -Name web | Undo-DotFleetDeployment -Profile system
Get-DotFleetNode -Name web | Undo-DotFleetDeployment -Generation 41 -WhatIf
```

## VM test

`nix/tests/deploy-magic-rollback.nix` boots a NixOS VM, arms the same `systemd-run` watchdog, stops SSH and drops firewall input, then asserts that the watchdog restores SSH without a confirmation file.
