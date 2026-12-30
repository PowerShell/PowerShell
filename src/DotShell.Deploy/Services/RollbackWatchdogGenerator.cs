// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Deploy.Domain;

namespace DotShell.Deploy.Services;

/// <summary>
/// Pure generation of remote rollback and magic-rollback scripts. No process execution.
/// </summary>
public static class RollbackWatchdogGenerator
{
    public const string RuntimeRoot = "/run/dotdeploy";

    public static string NewToken() => Guid.NewGuid().ToString("N");

    public static string TokenDirectory(string token) => $"{RuntimeRoot}/{token}";

    public static bool ShouldArm(string action, bool magicRollback) =>
        magicRollback && DeployAction.UsesMagicRollback(action);

    public static string RecordPreviousPathScript(string token, string profilePath)
    {
        string dir = TokenDirectory(token);
        return $"""
            set -eu
            umask 077
            mkdir -p -m 0700 '{RuntimeRoot}' '{dir}'
            PREV=$(readlink -f '{Escape(profilePath)}' || true)
            printf '%s\n' "$PREV" > '{dir}/prev'
            printf '%s\n' "$PREV"
            """;
    }

    public static string ArmScript(string token, string profilePath, string previousPath, int confirmTimeout, string activateCommand)
    {
        string dir = TokenDirectory(token);
        string unit = $"dotdeploy-watchdog-{token}";
        string rollback = AutoRollbackScript(profilePath, previousPath, activateCommand);
        return $"""
            set -eu
            umask 077
            mkdir -p -m 0700 '{RuntimeRoot}' '{dir}'
            printf '%s\n' '{Escape(previousPath)}' > '{dir}/prev'
            printf '%s\n' armed > '{dir}/armed'
            systemd-run --unit='{unit}' --property=CollectMode=inactive-or-failed --property=KillMode=process /bin/sh -c '
              sleep {confirmTimeout}
              if [ ! -f {dir}/confirmed ]; then
                logger -t dotdeploy "magic rollback {token}: confirmation missing, reverting"
                {rollback.Replace("'", "'\"'\"'")}
              else
                logger -t dotdeploy "magic rollback {token}: confirmed"
              fi
            '
            """;
    }

    public static string ConfirmScript(string token)
    {
        string dir = TokenDirectory(token);
        return $"""
            set -eu
            test -d '{dir}'
            printf '%s\n' confirmed > '{dir}/confirmed'
            """;
    }

    public static string AutoRollbackScript(string profilePath, string previousPath, string activateCommand)
    {
        return $"""
            set -eu
            if [ -n '{Escape(previousPath)}' ]; then
              ln -sfn '{Escape(previousPath)}' '{Escape(profilePath)}'
              {activateCommand}
            fi
            logger -t dotdeploy "auto rollback restored {Escape(previousPath)}"
            """;
    }

    public static string ActivationScript(DotFleetProfile profile, string storePath, string action)
    {
        if (string.Equals(profile.Type, "nixos", StringComparison.OrdinalIgnoreCase)
            || string.Equals(profile.Name, "system", StringComparison.OrdinalIgnoreCase))
        {
            return $"""
                set -eu
                nix-env -p '{Escape(profile.ProfilePath)}' --set '{Escape(storePath)}'
                '{Escape(storePath)}/bin/switch-to-configuration' '{Escape(action)}'
                """;
        }

        string script = string.IsNullOrEmpty(profile.ActivateScript) ? "./bin/activate" : profile.ActivateScript;
        string activatePath = script.StartsWith('/') ? script : $"{storePath.TrimEnd('/')}/{script.TrimStart('.', '/')}";
        return $"""
            set -eu
            mkdir -p "$(dirname '{Escape(profile.ProfilePath)}')"
            ln -sfn '{Escape(storePath)}' '{Escape(profile.ProfilePath)}'
            '{Escape(activatePath)}'
            """;
    }

    public static string PreviousActivateCommand(DotFleetProfile profile, string previousPath, string action)
    {
        if (string.IsNullOrEmpty(previousPath))
        {
            return "true";
        }

        if (string.Equals(profile.Type, "nixos", StringComparison.OrdinalIgnoreCase)
            || string.Equals(profile.Name, "system", StringComparison.OrdinalIgnoreCase))
        {
            string rollbackAction = string.Equals(action, DeployAction.Test, StringComparison.OrdinalIgnoreCase)
                ? DeployAction.Switch
                : action;
            if (string.Equals(rollbackAction, DeployAction.DryActivate, StringComparison.OrdinalIgnoreCase)
                || string.Equals(rollbackAction, DeployAction.Boot, StringComparison.OrdinalIgnoreCase))
            {
                rollbackAction = DeployAction.Switch;
            }

            return $"'{Escape(previousPath)}/bin/switch-to-configuration' {rollbackAction}";
        }

        string script = string.IsNullOrEmpty(profile.ActivateScript) ? "./bin/activate" : profile.ActivateScript;
        string activatePath = script.StartsWith('/') ? script : $"{previousPath.TrimEnd('/')}/{script.TrimStart('.', '/')}";
        return $"'{Escape(activatePath)}'";
    }

    public static string UndoScript(DotFleetProfile profile, int? generation)
    {
        if (generation is int number)
        {
            return $"""
                set -eu
                LINK='{Escape(profile.ProfilePath)}-{number}-link'
                if [ ! -e "$LINK" ]; then
                  LINK=$(ls -1d '{Escape(profile.ProfilePath)}'-*-link | sort -V | awk 'NR=={number}')
                fi
                PREV=$(readlink -f "$LINK")
                ln -sfn "$PREV" '{Escape(profile.ProfilePath)}'
                {PreviousActivateCommand(profile, "$PREV", DeployAction.Switch).Replace("'$PREV'", "$PREV")}
                """;
        }

        return $"""
            set -eu
            CURRENT=$(basename "$(readlink -f '{Escape(profile.ProfilePath)}')")
            PREV_LINK=$(ls -1d '{Escape(profile.ProfilePath)}'-*-link | sort -V | tail -n 2 | head -n 1)
            PREV=$(readlink -f "$PREV_LINK")
            ln -sfn "$PREV" '{Escape(profile.ProfilePath)}'
            {PreviousActivateCommand(profile, "$PREV", DeployAction.Switch).Replace("'$PREV'", "$PREV")}
            """;
    }

    private static string Escape(string value) => value.Replace("'", "'\"'\"'");
}
