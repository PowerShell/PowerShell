// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.Linq;
using DotShell.Nix.Abstractions;
using DotShell.Nix.Runtime;
using DotShell.Nix.Services;
using Xunit;

namespace PSTests.Parallel
{
    public sealed class FakeNixRunner : INixCommandRunner
    {
        public List<NixCommandRequest> Requests { get; } = new();

        public Func<NixCommandRequest, NixCommandResult> Handler { get; set; } =
            _ => new NixCommandResult { ExitCode = 0, StandardOutput = "{}", StandardError = string.Empty };

        public NixCommandResult Run(NixCommandRequest request)
        {
            Requests.Add(request);
            return Handler(request);
        }
    }

    public sealed class FakeGenerationStore : INixOsGenerationStore
    {
        public IReadOnlyList<NixOsGeneration> List()
        {
            return new[]
            {
                new NixOsGeneration
                {
                    Number = 42,
                    Current = true,
                    NixOsVersion = "25.05",
                    KernelVersion = "6.12.0",
                    StorePath = "/nix/store/example-nixos-system",
                },
            };
        }
    }

    public static class DotShellNixTests
    {
        [Fact]
        public static void FindPackageUsesSearchJsonAndHonorsLockFile()
        {
            var runner = new FakeNixRunner
            {
                Handler = _ => new NixCommandResult
                {
                    ExitCode = 0,
                    StandardOutput = """{"nixpkgs#hello":{"pname":"hello","version":"2.12","description":"GNU Hello"}}""",
                    StandardError = string.Empty,
                },
            };

            var packages = new NixPackageService(new NixCli(runner)).Find("hello");
            Assert.Single(packages);
            Assert.Equal("hello", packages[0].Name);
            Assert.Contains(runner.Requests, r => r.FileName == "nix" && r.Arguments.Any(a => a == "search") && r.Arguments.Any(a => a == "--json") && r.Arguments.Any(a => a == "--no-update-lock-file"));
        }

        [Fact]
        public static void ImperativeInstallIsRefusedWhenDisabled()
        {
            string previous = Environment.GetEnvironmentVariable(ImperativeInstallPolicy.EnvironmentVariable);
            Environment.SetEnvironmentVariable(ImperativeInstallPolicy.EnvironmentVariable, "0");
            try
            {
                var service = new NixProfileService(new NixCli(new FakeNixRunner()));
                var ex = Assert.Throws<InvalidOperationException>(() => service.Install("nixpkgs#hello"));
                Assert.Contains("DOTSHELL_ALLOW_IMPERATIVE_INSTALL=0", ex.Message);
            }
            finally
            {
                Environment.SetEnvironmentVariable(ImperativeInstallPolicy.EnvironmentVariable, previous);
            }
        }

        [Fact]
        public static void UpdateLockIsTheOnlyCommandThatOmitsNoUpdateLockFile()
        {
            var runner = new FakeNixRunner();
            new NixFlakeService(new NixCli(runner)).UpdateLock(".");
            Assert.Contains(runner.Requests, r => r.Arguments.Any(a => a == "update"));
            Assert.DoesNotContain("--no-update-lock-file", runner.Requests[0].Arguments.ToArray());
        }

        [Fact]
        public static void RebuildPassesTypedNixosRebuildArguments()
        {
            var runner = new FakeNixRunner
            {
                Handler = _ => new NixCommandResult { ExitCode = 0, StandardOutput = "ok", StandardError = string.Empty },
            };

            NixOsRebuildResult result = new NixOsRebuildService(new NixCli(runner))
                .Rebuild("dry-build", flake: ".#host", targetHost: "root@box", buildHost: "builder");

            Assert.True(result.Succeeded);
            NixCommandRequest request = Assert.Single(runner.Requests);
            Assert.Equal("nixos-rebuild", request.FileName);
            Assert.Equal(new[] { "dry-build", "--flake", ".#host", "--target-host", "root@box", "--build-host", "builder" }, request.Arguments);
        }

        [Fact]
        public static void DotEnvironmentRestoresNestedValues()
        {
            const string key = "DOTSHELL_TEST_NESTED_ENV";
            var original = Environment.GetEnvironmentVariable(key);
            var stack = new DotEnvironmentStack();
            try
            {
                Environment.SetEnvironmentVariable(key, null);
                stack.Enter(new Dictionary<string, string> { [key] = "outer" });
                stack.Enter(new Dictionary<string, string> { [key] = "inner" });
                Assert.Equal("inner", Environment.GetEnvironmentVariable(key));
                Assert.True(stack.Exit());
                Assert.Equal("outer", Environment.GetEnvironmentVariable(key));
                Assert.True(stack.Exit());
                Assert.Null(Environment.GetEnvironmentVariable(key));
                Assert.False(stack.Exit());
            }
            finally
            {
                Environment.SetEnvironmentVariable(key, original);
            }
        }

        [Fact]
        public static void GenerationStoreCanBeMocked()
        {
            IReadOnlyList<NixOsGeneration> generations = new FakeGenerationStore().List();
            Assert.Equal(42, generations[0].Number);
            Assert.True(generations[0].Current);
        }

        [Fact]
        public static void PrintDevEnvJsonIsParsedIntoVariables()
        {
            var runner = new FakeNixRunner
            {
                Handler = _ => new NixCommandResult
                {
                    ExitCode = 0,
                    StandardOutput = """{"variables":{"PATH":{"type":"exported","value":"/nix/store/bin"},"FOO":{"type":"exported","value":"bar"}}}""",
                    StandardError = string.Empty,
                },
            };

            IReadOnlyDictionary<string, string> env = new NixDevEnvService(new NixCli(runner)).GetEnvironment(".");
            Assert.Equal("bar", env["FOO"]);
            Assert.Contains("--no-update-lock-file", runner.Requests[0].Arguments.ToArray());
        }

        [Fact]
        public static void NixOsOptionFallsBackToNixosOptionCli()
        {
            var runner = new FakeNixRunner
            {
                Handler = _ => new NixCommandResult
                {
                    ExitCode = 0,
                    StandardOutput = "Value:\ntrue\n\nDescription:\nEnable Dot Shell\n",
                    StandardError = string.Empty,
                },
            };

            NixOsOptionInfo option = new NixOsOptionService(new NixCli(runner)).Get("programs.dotshell.enable");
            Assert.Equal("true", option.Value);
            Assert.Equal("nixos-option", Assert.Single(runner.Requests).FileName);
        }
    }
}
