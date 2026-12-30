# Copyright (c) Dot Shell contributors.
# Licensed under the MIT License.
#
# Simulates a DotDeploy magic-rollback: a detached systemd-run watchdog restores
# the previous system profile and SSH after a deployment that tears down sshd
# and firewall rules before confirmation.
{ pkgs, ... }:

{
  name = "deploy-magic-rollback";

  nodes.machine = { ... }: {
    services.openssh.enable = true;
    services.openssh.settings.PermitRootLogin = "yes";
    networking.firewall.allowedTCPPorts = [ 22 ];
    environment.systemPackages = [ pkgs.inetutils ];
    virtualisation.writableStore = true;
  };

  testScript = ''
    import time

    machine.start()
    machine.wait_for_unit("sshd.service")
    machine.wait_for_open_port(22)

    token = "rollback-test-token"
    confirm_timeout = 8
    watchdog = f"""
    set -eu
    TOKEN='{token}'
    DIR="/run/dotdeploy/$TOKEN"
    mkdir -p -m 0700 "$DIR"
    PREV=$(readlink -f /nix/var/nix/profiles/system)
    printf '%s\n' "$PREV" > "$DIR/prev"
    printf '%s\n' armed > "$DIR/armed"
    systemd-run --unit="dotdeploy-watchdog-$TOKEN" \
      --property=CollectMode=inactive-or-failed \
      --property=KillMode=process \
      /bin/sh -c '
        sleep {confirm_timeout}
        if [ ! -f /run/dotdeploy/{token}/confirmed ]; then
          logger -t dotdeploy "magic rollback {token}: confirmation missing, reverting"
          PREV=$(cat /run/dotdeploy/{token}/prev)
          ln -sfn "$PREV" /nix/var/nix/profiles/system
          if [ -x "$PREV/bin/switch-to-configuration" ]; then
            "$PREV/bin/switch-to-configuration" switch || true
          fi
          systemctl start sshd.service || true
          iptables -P INPUT ACCEPT || true
        else
          logger -t dotdeploy "magic rollback {token}: confirmed"
        fi
      '
    """

    machine.succeed(watchdog)
    machine.succeed("test -f /run/dotdeploy/%s/armed" % token)
    machine.succeed("systemctl is-active dotdeploy-watchdog-%s.service" % token)

    # Break SSH the way a bad activation might: stop sshd and drop inbound traffic.
    machine.succeed("systemctl stop sshd.service")
    machine.succeed("iptables -P INPUT DROP || true")
    machine.fail("systemctl is-active sshd.service")

    # No confirmation is written. The detached watchdog must survive the teardown.
    time.sleep(confirm_timeout + 6)

    machine.wait_for_unit("sshd.service")
    machine.wait_for_open_port(22)
    machine.succeed("systemctl is-active sshd.service")
    machine.succeed("journalctl -t dotdeploy --no-pager | grep -F 'magic rollback {token}'")
    machine.succeed("test ! -f /run/dotdeploy/%s/confirmed" % token)
  '';
}
