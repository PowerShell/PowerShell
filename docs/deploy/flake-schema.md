# `dotDeploy` flake schema

Export a `dotDeploy` attribute from the consumer flake. Dot Shell evaluates `.#dotDeploy` with `nix eval --json --no-update-lock-file`.

```nix
{
  outputs = { self, nixpkgs, dotshell }: {
    nixosConfigurations.web = nixpkgs.lib.nixosSystem { /* ... */ };

    dotDeploy = dotshell.lib.dotDeploy {
      defaults = {
        sshUser = "root";
        magicRollback = true;
        autoRollback = true;
        confirmTimeout = 30;
        activationTimeout = 240;
      };
      nodes.web = {
        hostname = "10.0.0.10";
        tags = [ "prod" "edge" ];
        profiles.system = {
          user = "root";
          path = dotshell.lib.activate.nixos self.nixosConfigurations.web;
        };
        profiles.metrics = {
          user = "metrics";
          profilePath = "/nix/var/nix/profiles/per-user/metrics/metrics";
          path = dotshell.lib.activate.custom self.packages.x86_64-linux.metrics "./bin/activate";
        };
        keys.tls = {
          keyFile = ./secrets/tls.key;
          destDir = "/run/keys";
          permissions = "0400";
          uploadAt = "pre-activation";
          restartUnits = [ "nginx.service" ];
        };
        install = {
          diskoConfig = ./disko/web.nix;
          diskoMode = "format,mount";
          extraFiles = ./extra/web;
        };
      };
    };
  };
}
```

## `meta.defaults`

| Field | Default |
| --- | --- |
| `sshUser` | `root` |
| `sshOpts` | `[ ]` |
| `buildOnTarget` | `false` |
| `magicRollback` | `true` |
| `autoRollback` | `true` |
| `confirmTimeout` | `30` seconds |
| `activationTimeout` | `240` seconds |
| `allowLocalDeployment` | `false` |

## Nodes

`hostname` defaults to the node name. `sshPort` defaults to `22`. Profiles inherit rollback timeouts from the node and then from `meta.defaults`.

Each key must set exactly one of `keyFile`, `keyCommand`, or `text`. `destDir` defaults to `/run/keys` (tmpfs). `uploadAt` is `pre-activation` or `post-activation`.

## Colmena migration

```nix
dotDeploy = dotshell.lib.fromColmena (import ./hive.nix);
```

`fromColmena` maps `deployment.targetHost`, `targetUser`, `targetPort`, `tags`, and `deployment.keys` onto `dotDeploy.nodes`.
