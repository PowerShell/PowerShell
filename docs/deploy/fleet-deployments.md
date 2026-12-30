# Fleet deployments

```powershell
Import-Module DotShell.Deploy

$fleet = Get-DotFleetNode -Flake . -Tag prod -ExcludeTag db
$fleet | Build-DotFleet -Parallel 4 | Deploy-DotFleet -Action switch -Canary -CanaryCount 1
```

## Selection

`Get-DotFleetNode` evaluates fleet metadata once. Filter with `-Name`, `-Tag`, and `-ExcludeTag`. Tags are conjunctive: every requested tag must be present.

## Build then deploy

`Build-DotFleet` emits `DotBuildResult` objects that pipe into `Deploy-DotFleet`. When `buildOnTarget` is true, the closure is built over SSH instead of locally. `-NoSubstitute` disables substituters for the local build.

## Remote commands

```powershell
Get-DotFleetNode -Tag prod | Invoke-DotFleetCommand -Command 'uname -a' -Parallel 8
```

Each node returns `DotExecResult` with `ExitCode`, `StdOut`, `StdErr`, and `Duration`.

## Keys

```powershell
Get-DotFleetNode -Name web | Upload-DotFleetKey -KeyName tls
```

The client hashes the secret, compares the remote SHA-256, and skips the upload when content is unchanged. `-Force` uploads anyway. Changed keys restart `restartUnits`. The remote script uses `umask 077`, `mktemp`, `chown`, `chmod`, and `mv`. Secret bytes travel on SSH stdin.

## Canary

`-Canary` deploys the first node, or `-CanaryCount N` nodes. Each canary must succeed, confirm magic rollback, and pass optional `-HealthCheck`. Failure aborts the rest of the fleet.

## Actions

| Action | Magic rollback |
| --- | --- |
| `switch` | yes, when enabled |
| `test` | yes, when enabled |
| `boot` | no |
| `dry-activate` | no |
