// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DotShell.Deploy.Abstractions;
using DotShell.Deploy.Domain;
using DotShell.Deploy.Parsing;
using DotShell.Deploy.Runtime;
using DotShell.Deploy.Services;
using Xunit;

namespace PSTests.Parallel
{
    public sealed class FakeDeployProcessRunner : IProcessRunner
    {
        public List<ProcessRequest> Requests { get; } = new();

        public Func<ProcessRequest, ProcessResult> Handler { get; set; } =
            _ => Ok();

        public ProcessResult Run(ProcessRequest request)
        {
            Requests.Add(request);
            return Handler(request);
        }

        public static ProcessResult Ok(string stdout = "", string stderr = "") => new()
        {
            ExitCode = 0,
            StandardOutput = stdout,
            StandardError = stderr,
        };

        public static ProcessResult Fail(int exitCode = 1, string stderr = "failed") => new()
        {
            ExitCode = exitCode,
            StandardOutput = string.Empty,
            StandardError = stderr,
        };
    }

    public sealed class FakeDeployNixRunner : INixCommandRunner
    {
        public List<NixCommandRequest> Requests { get; } = new();

        public Func<NixCommandRequest, ProcessResult> Handler { get; set; } =
            _ => FakeDeployProcessRunner.Ok("{}");

        public ProcessResult Run(NixCommandRequest request)
        {
            Requests.Add(request);
            return Handler(request);
        }
    }

    public sealed class FakeDeploySshRunner : ISshCommandRunner
    {
        public List<SshCommandRequest> Requests { get; } = new();

        public Func<SshCommandRequest, ProcessResult> Handler { get; set; } =
            _ => FakeDeployProcessRunner.Ok();

        public ProcessResult Run(SshCommandRequest request)
        {
            Requests.Add(request);
            return Handler(request);
        }
    }

    public static class DotShellDeployTests
    {
        private const string FleetJson = """
            {
              "meta": {
                "defaults": {
                  "sshUser": "root",
                  "sshOpts": [],
                  "buildOnTarget": false,
                  "magicRollback": true,
                  "autoRollback": true,
                  "confirmTimeout": 30,
                  "activationTimeout": 240,
                  "allowLocalDeployment": false
                }
              },
              "nodes": {
                "web": {
                  "name": "web",
                  "hostname": "web.example",
                  "tags": ["prod", "edge"],
                  "sshUser": "root",
                  "sshPort": 22,
                  "profiles": {
                    "system": {
                      "name": "system",
                      "type": "nixos",
                      "profilePath": "/nix/var/nix/profiles/system",
                      "user": "root",
                      "path": "/nix/store/web-system",
                      "magicRollback": true,
                      "autoRollback": true,
                      "confirmTimeout": 30,
                      "activationTimeout": 240
                    }
                  },
                  "keys": {
                    "tls": {
                      "name": "tls",
                      "source": "keyFile",
                      "destDir": "/run/keys",
                      "user": "root",
                      "group": "root",
                      "permissions": "0400",
                      "uploadAt": "pre-activation",
                      "restartUnits": ["nginx.service"],
                      "keyFile": "KEYFILE"
                    }
                  }
                },
                "db": {
                  "name": "db",
                  "hostname": "db.example",
                  "tags": ["prod", "db"],
                  "sshUser": "deploy",
                  "sshPort": 2222,
                  "profiles": {
                    "system": {
                      "name": "system",
                      "type": "nixos",
                      "profilePath": "/nix/var/nix/profiles/system",
                      "user": "root",
                      "path": "/nix/store/db-system"
                    }
                  },
                  "keys": {}
                },
                "lab": {
                  "name": "lab",
                  "hostname": "lab.example",
                  "tags": ["dev"],
                  "profiles": {
                    "system": {
                      "name": "system",
                      "type": "nixos",
                      "profilePath": "/nix/var/nix/profiles/system",
                      "user": "root",
                      "path": "/nix/store/lab-system"
                    }
                  }
                }
              }
            }
            """;

        [Fact]
        public static void FleetMetadataParsingHonorsDefaultsAndProfiles()
        {
            (DotDeployDefaults defaults, IReadOnlyList<DotFleetNode> nodes) = FleetMetadataParser.Parse(FleetJson);
            Assert.Equal("root", defaults.SshUser);
            Assert.True(defaults.MagicRollback);
            Assert.Equal(30, defaults.ConfirmTimeout);
            Assert.Equal(3, nodes.Count);
            DotFleetNode web = nodes.Single(node => node.Name == "web");
            Assert.Equal("web.example", web.Hostname);
            Assert.Equal("/nix/store/web-system", web.Profiles["system"].Path);
            Assert.Equal("0400", web.Keys["tls"].Permissions);
        }

        [Fact]
        public static void TagAndNameFiltersSelectExpectedNodes()
        {
            (_, IReadOnlyList<DotFleetNode> nodes) = FleetMetadataParser.Parse(FleetJson);
            IReadOnlyList<DotFleetNode> prod = FleetMetadataParser.Filter(nodes, names: null, tags: new[] { "prod" }, excludeTags: null);
            Assert.Equal(new[] { "db", "web" }, prod.Select(node => node.Name).OrderBy(name => name).ToArray());

            IReadOnlyList<DotFleetNode> named = FleetMetadataParser.Filter(nodes, names: new[] { "lab" }, tags: null, excludeTags: null);
            Assert.Single(named);

            IReadOnlyList<DotFleetNode> withoutDb = FleetMetadataParser.Filter(nodes, names: null, tags: new[] { "prod" }, excludeTags: new[] { "db" });
            Assert.Equal("web", Assert.Single(withoutDb).Name);
        }

        [Fact]
        public static void DiscoveryEvalUsesJsonAndNoUpdateLockFile()
        {
            var nix = new FakeDeployNixRunner
            {
                Handler = _ => FakeDeployProcessRunner.Ok(FleetJson),
            };

            IReadOnlyList<DotFleetNode> nodes = new FleetDiscoveryService(new NixCli(nix)).GetNodes(".", tags: new[] { "dev" });
            Assert.Equal("lab", Assert.Single(nodes).Name);
            NixCommandRequest request = Assert.Single(nix.Requests);
            Assert.Contains("--json", request.Arguments);
            Assert.Contains("--no-update-lock-file", request.Arguments);
            Assert.Contains(".#dotDeploy", request.Arguments);
        }

        [Fact]
        public static void ParallelBuildsEmitStorePaths()
        {
            (_, IReadOnlyList<DotFleetNode> nodes) = FleetMetadataParser.Parse(FleetJson);
            var nix = new FakeDeployNixRunner
            {
                Handler = request =>
                {
                    string path = request.Arguments[request.Arguments.Count - 1];
                    return FakeDeployProcessRunner.Ok(path + "-built");
                },
            };

            IReadOnlyList<DotBuildResult> results = new FleetBuildService(new NixCli(nix), new SshCli(new FakeDeploySshRunner()))
                .Build(nodes.Where(node => node.Name is "web" or "db").ToList(), parallel: 2);

            Assert.Equal(2, results.Count);
            Assert.All(results, result => Assert.True(result.Succeeded));
            Assert.Contains(nix.Requests, request => request.Arguments.Contains("build") && request.Arguments.Contains("--no-update-lock-file"));
        }

        [Fact]
        public static void CanaryAbortSkipsRemainingFleet()
        {
            (_, IReadOnlyList<DotFleetNode> nodes) = FleetMetadataParser.Parse(FleetJson);
            DotFleetNode db = nodes.Single(node => node.Name == "db");
            DotFleetNode lab = nodes.Single(node => node.Name == "lab");

            var nix = new FakeDeployNixRunner { Handler = _ => FakeDeployProcessRunner.Ok() };
            var ssh = new FakeDeploySshRunner
            {
                Handler = request =>
                {
                    if (request.Target.Host == "db.example"
                        && request.RemoteCommand.Contains("nix-env -p", StringComparison.Ordinal)
                        && request.RemoteCommand.Contains("/nix/store/db-system", StringComparison.Ordinal))
                    {
                        return FakeDeployProcessRunner.Fail(stderr: "activation failed");
                    }

                    if (request.RemoteCommand.Contains("/prev", StringComparison.Ordinal) || request.RemoteCommand.Contains("readlink", StringComparison.Ordinal))
                    {
                        return FakeDeployProcessRunner.Ok("/nix/store/old-system\n");
                    }

                    return FakeDeployProcessRunner.Ok();
                },
            };

            var keys = new KeyUploadService(new SshCli(ssh), new KeyMaterialResolver(new NixCli(nix), new FakeDeployProcessRunner()));
            var deploy = new DeployService(new NixCli(nix), new SshCli(ssh), new FleetBuildService(new NixCli(nix), new SshCli(ssh)), keys);
            IReadOnlyList<DotDeployResult> results = deploy.Deploy(
                new[] { db, lab },
                new[]
                {
                    new DotBuildResult { Node = db, Profile = "system", StorePath = "/nix/store/db-system", ExitCode = 0 },
                    new DotBuildResult { Node = lab, Profile = "system", StorePath = "/nix/store/lab-system", ExitCode = 0 },
                },
                new DeployOptions { Canary = true, Action = "switch", Parallel = 1 });

            Assert.Contains(results, result => result.Node.Name == "db" && result.RolledBack);
            Assert.Contains(results, result => result.Node.Name == "lab" && result.Error.Contains("canary", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(nix.Requests, request => request.Arguments.Any(argument => argument.Contains("lab.example", StringComparison.Ordinal)));
        }

        [Fact]
        public static void AutoRollbackRunsWhenActivationFails()
        {
            DotFleetNode db = FleetMetadataParser.Parse(FleetJson).Nodes.Single(node => node.Name == "db");
            var ssh = new FakeDeploySshRunner
            {
                Handler = request =>
                {
                    if (request.RemoteCommand.Contains("nix-env -p", StringComparison.Ordinal)
                        && request.RemoteCommand.Contains("/nix/store/db-system", StringComparison.Ordinal))
                    {
                        return FakeDeployProcessRunner.Fail();
                    }

                    if (request.RemoteCommand.Contains("readlink", StringComparison.Ordinal))
                    {
                        return FakeDeployProcessRunner.Ok("/nix/store/old-system\n");
                    }

                    return FakeDeployProcessRunner.Ok();
                },
            };

            var nix = new FakeDeployNixRunner { Handler = _ => FakeDeployProcessRunner.Ok() };
            var keys = new KeyUploadService(new SshCli(ssh), new KeyMaterialResolver(new NixCli(nix), new FakeDeployProcessRunner()));
            DotDeployResult result = new DeployService(new NixCli(nix), new SshCli(ssh), new FleetBuildService(new NixCli(nix), new SshCli(ssh)), keys)
                .Deploy(
                    new[] { db },
                    new[] { new DotBuildResult { Node = db, Profile = "system", StorePath = "/nix/store/db-system", ExitCode = 0 } },
                    new DeployOptions { Action = "switch", Parallel = 1, MagicRollback = false })
                .Single();

            Assert.True(result.RolledBack);
            Assert.Contains(ssh.Requests, request => request.RemoteCommand.Contains("ln -sfn '/nix/store/old-system'", StringComparison.Ordinal));
            Assert.Contains(ssh.Requests, request => request.RemoteCommand.Contains("/nix/store/old-system/bin/switch-to-configuration", StringComparison.Ordinal));
        }

        [Fact]
        public static void MagicRollbackArmsWatchdogAndConfirmsOnFreshSsh()
        {
            string arm = RollbackWatchdogGenerator.ArmScript("abc123", "/nix/var/nix/profiles/system", "/nix/store/old", 30, "'/nix/store/old/bin/switch-to-configuration' switch");
            Assert.Contains("systemd-run --unit='dotdeploy-watchdog-abc123'", arm);
            Assert.Contains("CollectMode=inactive-or-failed", arm);
            Assert.Contains("KillMode=process", arm);
            Assert.Contains("logger -t dotdeploy", arm);
            Assert.True(RollbackWatchdogGenerator.ShouldArm("switch", true));
            Assert.True(RollbackWatchdogGenerator.ShouldArm("test", true));
            Assert.False(RollbackWatchdogGenerator.ShouldArm("boot", true));
            Assert.False(RollbackWatchdogGenerator.ShouldArm("dry-activate", true));

            DotFleetNode db = FleetMetadataParser.Parse(FleetJson).Nodes.Single(node => node.Name == "db");
            var ssh = new FakeDeploySshRunner
            {
                Handler = request =>
                {
                    if (request.RemoteCommand.Contains("readlink", StringComparison.Ordinal))
                    {
                        return FakeDeployProcessRunner.Ok("/nix/store/old-system\n");
                    }

                    return FakeDeployProcessRunner.Ok();
                },
            };
            var nix = new FakeDeployNixRunner { Handler = _ => FakeDeployProcessRunner.Ok() };
            var keys = new KeyUploadService(new SshCli(ssh), new KeyMaterialResolver(new NixCli(nix), new FakeDeployProcessRunner()));
            DotDeployResult result = new DeployService(new NixCli(nix), new SshCli(ssh), new FleetBuildService(new NixCli(nix), new SshCli(ssh)), keys)
                .Deploy(
                    new[] { db },
                    new[] { new DotBuildResult { Node = db, Profile = "system", StorePath = "/nix/store/db-system", ExitCode = 0 } },
                    new DeployOptions { Action = "switch", Parallel = 1 })
                .Single();

            Assert.True(result.Succeeded);
            Assert.True(result.MagicRollbackArmed);
            Assert.True(result.Confirmed);
            Assert.Contains(ssh.Requests, request => request.RemoteCommand.Contains("systemd-run", StringComparison.Ordinal));
            SshCommandRequest confirm = Assert.Single(ssh.Requests, request => request.DisableControlMaster && request.RemoteCommand.Contains("/confirmed", StringComparison.Ordinal));
            Assert.True(confirm.DisableControlMaster);
            IReadOnlyList<string> confirmArgs = ProcessSshCommandRunner.BuildArguments(confirm);
            Assert.Contains("ControlPath=none", confirmArgs);
        }

        [Fact]
        public static void KeyUploadSkipsUnchangedHashAndRestartsOnlyOnChange()
        {
            string keyPath = Path.Combine(Path.GetTempPath(), "dotdeploy-tls-" + Guid.NewGuid().ToString("N"));
            File.WriteAllText(keyPath, "secret-bytes");
            try
            {
                string json = FleetJson.Replace("KEYFILE", keyPath.Replace("\\", "\\\\"));
                DotFleetNode web = AllowLocal(FleetMetadataParser.Parse(json).Nodes.Single(node => node.Name == "web"));
                string hash = KeyUploadScriptGenerator.ComputeSha256(Encoding.UTF8.GetBytes("secret-bytes"));

                var sshSkip = new FakeDeploySshRunner
                {
                    Handler = request => request.RemoteCommand.Contains("sha256sum", StringComparison.Ordinal)
                        ? FakeDeployProcessRunner.Ok(hash + "\n")
                        : FakeDeployProcessRunner.Ok(),
                };
                var resolver = new KeyMaterialResolver(new NixCli(new FakeDeployNixRunner()), new FakeDeployProcessRunner());
                DotKeyUploadResult skipped = new KeyUploadService(new SshCli(sshSkip), resolver).Upload(new[] { web }).Single();
                Assert.True(skipped.SkippedUnchanged);
                Assert.Empty(skipped.RestartedUnits);
                Assert.DoesNotContain(sshSkip.Requests, request => request.StandardInput is not null);

                var sshUpload = new FakeDeploySshRunner
                {
                    Handler = request =>
                    {
                        if (request.StandardInput is not null)
                        {
                            Assert.DoesNotContain("secret-bytes", request.RemoteCommand);
                            return FakeDeployProcessRunner.Ok(hash + "\n");
                        }

                        if (request.RemoteCommand.Contains("sha256sum", StringComparison.Ordinal) && request.StandardInput is null
                            && !request.RemoteCommand.Contains("mktemp", StringComparison.Ordinal))
                        {
                            return FakeDeployProcessRunner.Ok("deadbeef\n");
                        }

                        return FakeDeployProcessRunner.Ok();
                    },
                };

                DotKeyUploadResult uploaded = new KeyUploadService(new SshCli(sshUpload), resolver).Upload(new[] { web }).Single();
                Assert.True(uploaded.Uploaded);
                Assert.Contains("nginx.service", uploaded.RestartedUnits);
                Assert.Contains(sshUpload.Requests, request => request.RemoteCommand.Contains("umask 077", StringComparison.Ordinal));
                Assert.Contains(sshUpload.Requests, request => request.RemoteCommand.Contains("mktemp", StringComparison.Ordinal));
            }
            finally
            {
                File.Delete(keyPath);
            }
        }

        [Fact]
        public static void UndoInvokesPreviousGenerationSwitch()
        {
            DotFleetNode web = FleetMetadataParser.Parse(FleetJson).Nodes.Single(node => node.Name == "web");
            var ssh = new FakeDeploySshRunner { Handler = _ => FakeDeployProcessRunner.Ok("rolled back") };
            DotDeployResult result = new UndoDeploymentService(new SshCli(ssh)).Undo(new[] { web }, "system", generation: 41).Single();
            Assert.True(result.Succeeded);
            Assert.Contains("switch-to-configuration", ssh.Requests[0].RemoteCommand);
            Assert.Contains("41", ssh.Requests[0].RemoteCommand);
        }

        [Fact]
        public static void InstallPlansKexecDiskoExtraFilesAndNixosInstall()
        {
            var request = new InstallRequest
            {
                TargetHost = "192.0.2.10",
                Flake = ".",
                FlakeAttr = ".#nixosConfigurations.web",
                KexecUrl = "https://example/nixos-kexec.tar.gz",
                DiskoConfig = "./disko.nix",
                ExtraFiles = "./extra",
                GenerateHardwareConfig = Path.Combine(Path.GetTempPath(), "hw-" + Guid.NewGuid().ToString("N") + ".nix"),
                DiskoMode = "format,mount",
            };

            IReadOnlyList<InstallStep> plan = InstallPlanBuilder.Build(request);
            Assert.Equal(
                new[] { "kexec", "hardware-config", "disko", "extra-files", "extra-files-install", "local-build", "copy-closure", "nixos-install", "unmount", "reboot" },
                plan.Select(step => step.Name).ToArray());

            var nix = new FakeDeployNixRunner
            {
                Handler = req => req.Arguments.Contains("build")
                    ? FakeDeployProcessRunner.Ok("/nix/store/installed-system\n")
                    : FakeDeployProcessRunner.Ok(),
            };
            var ssh = new FakeDeploySshRunner
            {
                Handler = req => req.RemoteCommand.Contains("nixos-generate-config", StringComparison.Ordinal)
                    ? FakeDeployProcessRunner.Ok("{ ... }")
                    : FakeDeployProcessRunner.Ok(),
            };

            DotInstallResult result = new InstallService(new NixCli(nix), new SshCli(ssh)).Install(request);
            Assert.True(result.Succeeded);
            Assert.Equal("/nix/store/installed-system", result.SystemPath);
            Assert.Contains(ssh.Requests, req => req.RemoteCommand.Contains("nixos-install --no-root-passwd --root /mnt", StringComparison.Ordinal));
            Assert.True(File.Exists(request.GenerateHardwareConfig));
            File.Delete(request.GenerateHardwareConfig!);
        }

        [Fact]
        public static void InstallWhatIfDoesNotTouchRemoteHost()
        {
            var nix = new FakeDeployNixRunner();
            var ssh = new FakeDeploySshRunner();
            DotInstallResult result = new InstallService(new NixCli(nix), new SshCli(ssh)).Install(new InstallRequest
            {
                TargetHost = "192.0.2.10",
                WhatIf = true,
                KexecUrl = "https://example/kexec.tar.gz",
                DiskoConfig = "./disko.nix",
            });

            Assert.True(result.WhatIf);
            Assert.Empty(nix.Requests);
            Assert.Empty(ssh.Requests);
            Assert.Contains("kexec", result.Steps);
            Assert.Contains("nixos-install", result.Steps);
        }

        [Fact]
        public static void NixRunnerNeverBypassesRequireSigs()
        {
            var runner = new ProcessNixCommandRunner(new FakeDeployProcessRunner());
            Assert.Throws<InvalidOperationException>(() => runner.Run(new NixCommandRequest
            {
                FileName = "nix",
                Arguments = new[] { "copy", "--no-check-sigs", "/nix/store/x" },
            }));
        }

        private static DotFleetNode AllowLocal(DotFleetNode node)
        {
            return new DotFleetNode
            {
                Name = node.Name,
                Hostname = node.Hostname,
                Tags = node.Tags,
                SshUser = node.SshUser,
                SshPort = node.SshPort,
                SshOpts = node.SshOpts,
                BuildOnTarget = node.BuildOnTarget,
                Substituters = node.Substituters,
                MagicRollback = node.MagicRollback,
                AutoRollback = node.AutoRollback,
                ConfirmTimeout = node.ConfirmTimeout,
                ActivationTimeout = node.ActivationTimeout,
                AllowLocalDeployment = true,
                Profiles = node.Profiles,
                Keys = node.Keys,
                Install = node.Install,
                Flake = node.Flake,
            };
        }
    }
}
