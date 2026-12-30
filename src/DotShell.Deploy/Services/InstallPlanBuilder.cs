// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Deploy.Domain;

namespace DotShell.Deploy.Services;

public sealed class InstallRequest
{
    public DotFleetNode? Node { get; init; }

    public required string TargetHost { get; init; }

    public string Flake { get; init; } = ".";

    public string? FlakeAttr { get; init; }

    public int SshPort { get; init; } = 22;

    public string DiskoMode { get; init; } = "format,mount";

    public string? DiskoConfig { get; init; }

    public string? KexecUrl { get; init; }

    public string? ExtraFiles { get; init; }

    public string? GenerateHardwareConfig { get; init; }

    public string HardwareConfigMode { get; init; } = "nixos-generate-config";

    public string BuildOn { get; init; } = "auto";

    public bool NoReboot { get; init; }

    public bool VmTest { get; init; }

    public bool WhatIf { get; init; }

    public string SshUser { get; init; } = "root";
}

public sealed class InstallStep
{
    public required string Name { get; init; }

    public required string Kind { get; init; }

    public string? FileName { get; init; }

    public IReadOnlyList<string> Arguments { get; init; } = Array.Empty<string>();

    public string? RemoteCommand { get; init; }

    public bool Destructive { get; init; }
}

/// <summary>
/// Builds the nixos-anywhere lifecycle as an ordered, inspectable plan.
/// </summary>
public static class InstallPlanBuilder
{
    public static IReadOnlyList<InstallStep> Build(InstallRequest request)
    {
        var steps = new List<InstallStep>();
        string flakeAttr = request.FlakeAttr
            ?? (request.Node is null ? $"{request.Flake}#nixosConfigurations.machine" : $"{request.Node.Flake}#nixosConfigurations.{request.Node.Name}");

        if (!string.IsNullOrWhiteSpace(request.KexecUrl))
        {
            steps.Add(new InstallStep
            {
                Name = "kexec",
                Kind = "ssh",
                RemoteCommand = $"curl -L '{request.KexecUrl}' | tar -xz -C /root && /root/kexec/run || kexec -e",
                Destructive = true,
            });
        }

        if (!string.IsNullOrWhiteSpace(request.GenerateHardwareConfig))
        {
            string remote = string.Equals(request.HardwareConfigMode, "nixos-facter", StringComparison.OrdinalIgnoreCase)
                ? "nixos-facter"
                : "nixos-generate-config --no-filesystems --show-hardware-config";
            steps.Add(new InstallStep
            {
                Name = "hardware-config",
                Kind = "ssh-capture",
                RemoteCommand = remote,
            });
        }

        if (!string.IsNullOrWhiteSpace(request.DiskoConfig))
        {
            steps.Add(new InstallStep
            {
                Name = "disko",
                Kind = "ssh",
                RemoteCommand = $"nix --extra-experimental-features 'nix-command flakes' run --no-update-lock-file github:nix-community/disko -- --mode {request.DiskoMode} --flake '{request.DiskoConfig}'",
                Destructive = request.DiskoMode.Contains("format", StringComparison.OrdinalIgnoreCase),
            });
        }

        if (!string.IsNullOrWhiteSpace(request.ExtraFiles))
        {
            steps.Add(new InstallStep
            {
                Name = "extra-files",
                Kind = "nix",
                FileName = "nix",
                Arguments = new[]
                {
                    "--extra-experimental-features", "nix-command flakes",
                    "copy", "--no-update-lock-file", "--to", $"ssh://{request.SshUser}@{request.TargetHost}",
                    request.ExtraFiles,
                },
            });
            steps.Add(new InstallStep
            {
                Name = "extra-files-install",
                Kind = "ssh",
                RemoteCommand = $"mkdir -p /mnt && cp -a '{request.ExtraFiles}/.' /mnt/ && chmod -R go-rwx /mnt/etc/ssh /mnt/root 2>/dev/null || true",
            });
        }

        bool remoteBuild = string.Equals(request.BuildOn, "remote", StringComparison.OrdinalIgnoreCase)
            || (string.Equals(request.BuildOn, "auto", StringComparison.OrdinalIgnoreCase) && request.Node?.BuildOnTarget == true);

        if (remoteBuild)
        {
            steps.Add(new InstallStep
            {
                Name = "remote-build",
                Kind = "ssh",
                RemoteCommand = $"nix --extra-experimental-features 'nix-command flakes' build --no-update-lock-file --no-link --print-out-paths '{flakeAttr}.config.system.build.toplevel'",
            });
        }
        else
        {
            steps.Add(new InstallStep
            {
                Name = "local-build",
                Kind = "nix",
                FileName = "nix",
                Arguments = new[]
                {
                    "--extra-experimental-features", "nix-command flakes",
                    "build", "--no-update-lock-file", "--no-link", "--print-out-paths",
                    $"{flakeAttr}.config.system.build.toplevel",
                },
            });
            steps.Add(new InstallStep
            {
                Name = "copy-closure",
                Kind = "nix",
                FileName = "nix",
                Arguments = new[]
                {
                    "--extra-experimental-features", "nix-command flakes",
                    "copy", "--no-update-lock-file", "--to", $"ssh-ng://{request.SshUser}@{request.TargetHost}",
                    "$SYSTEM_PATH",
                },
            });
        }

        steps.Add(new InstallStep
        {
            Name = "nixos-install",
            Kind = "ssh",
            RemoteCommand = "nixos-install --no-root-passwd --root /mnt --system \"$SYSTEM_PATH\"",
            Destructive = true,
        });

        if (request.VmTest)
        {
            steps.Add(new InstallStep
            {
                Name = "vm-test",
                Kind = "ssh",
                RemoteCommand = "true # vm-test dry-run: skip reboot",
            });
        }
        else
        {
            steps.Add(new InstallStep
            {
                Name = "unmount",
                Kind = "ssh",
                RemoteCommand = "umount -R /mnt || true",
            });

            if (!request.NoReboot)
            {
                steps.Add(new InstallStep
                {
                    Name = "reboot",
                    Kind = "ssh",
                    RemoteCommand = "reboot",
                    Destructive = true,
                });
            }
        }

        return steps;
    }
}
