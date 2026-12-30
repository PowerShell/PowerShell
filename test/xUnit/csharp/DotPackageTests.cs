// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System;
using System.IO;
using System.Linq;
using DotShell.Nix.Models;
using DotShell.Nix.Services;
using Xunit;

namespace PSTests.Parallel
{
    public static class DotPackageTests
    {
        [Theory]
        [InlineData(DotPackageKind.Script)]
        [InlineData(DotPackageKind.Binary)]
        [InlineData(DotPackageKind.Hybrid)]
        public static void NewDotPackageScaffoldsEachKind(DotPackageKind kind)
        {
            string root = CreateTempDirectory();
            try
            {
                DotPackageScaffoldResult result = new DotPackageScaffoldService().Create(new DotPackageScaffoldRequest
                {
                    Name = "Hello Pack",
                    Path = root,
                    Kind = kind,
                    Version = "1.2.3",
                    Author = "Tester",
                    License = "MIT",
                    Description = "Scaffold test",
                });

                Assert.Equal("HelloPack", result.Name);
                Assert.True(Directory.Exists(result.Path));
                Assert.True(File.Exists(Path.Combine(result.Path, "HelloPack.dsd")));
                Assert.True(File.Exists(Path.Combine(result.Path, "package.nix")));
                Assert.True(File.Exists(Path.Combine(result.Path, "flake.nix")));
                Assert.Contains("buildDotShellPackage", File.ReadAllText(Path.Combine(result.Path, "package.nix")));
                Assert.Contains("ModuleVersion = '1.2.3'", File.ReadAllText(Path.Combine(result.Path, "HelloPack.dsd")));

                if (kind is DotPackageKind.Script or DotPackageKind.Hybrid)
                {
                    Assert.True(File.Exists(Path.Combine(result.Path, "HelloPack.dsm")));
                }

                if (kind is DotPackageKind.Binary or DotPackageKind.Hybrid)
                {
                    Assert.True(File.Exists(Path.Combine(result.Path, "HelloPack.csproj")));
                    Assert.True(File.Exists(Path.Combine(result.Path, "Cmdlets", "GetHelloPackCommand.cs")));
                }
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [Fact]
        public static void TestDotPackageAcceptsValidScaffold()
        {
            string root = CreateTempDirectory();
            try
            {
                DotPackageScaffoldResult scaffold = new DotPackageScaffoldService().Create(new DotPackageScaffoldRequest
                {
                    Name = "ValidModule",
                    Path = root,
                    Kind = DotPackageKind.Script,
                });

                DotPackageValidationResult result = new DotPackageValidationService().Validate(scaffold.Path);
                Assert.True(result.IsValid, string.Join("; ", result.Errors));
                Assert.Equal("ValidModule", result.ModuleName);
                Assert.Equal(DotPackageKind.Script, result.Kind);
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [Fact]
        public static void TestDotPackageReportsMissingManifest()
        {
            string root = CreateTempDirectory();
            try
            {
                string module = Path.Combine(root, "Broken");
                Directory.CreateDirectory(module);
                File.WriteAllText(Path.Combine(module, "Broken.dsm"), "function Get-Broken { 'x' }");

                DotPackageValidationResult result = new DotPackageValidationService().Validate(module);
                Assert.False(result.IsValid);
                Assert.Contains(result.Errors, error => error.Contains("Missing module manifest", StringComparison.OrdinalIgnoreCase));
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [Fact]
        public static void TestDotPackageReportsBadRootModule()
        {
            string root = CreateTempDirectory();
            try
            {
                string module = Path.Combine(root, "BadRoot");
                Directory.CreateDirectory(module);
                File.WriteAllText(Path.Combine(module, "BadRoot.dsd"), "@{\n    RootModule = 'Missing.dsm'\n    ModuleVersion = '1.0.0'\n    FunctionsToExport = @('Get-BadRoot')\n}\n");

                DotPackageValidationResult result = new DotPackageValidationService().Validate(module);
                Assert.False(result.IsValid);
                Assert.Contains(result.Errors, error => error.Contains("RootModule", StringComparison.OrdinalIgnoreCase));
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [Fact]
        public static void TestDotPackageReportsInvalidJson()
        {
            string root = CreateTempDirectory();
            try
            {
                DotPackageScaffoldResult scaffold = new DotPackageScaffoldService().Create(new DotPackageScaffoldRequest
                {
                    Name = "JsonModule",
                    Path = root,
                    Kind = DotPackageKind.Script,
                });
                File.WriteAllText(Path.Combine(scaffold.Path, "package.json"), "{ not-json");

                DotPackageValidationResult result = new DotPackageValidationService().Validate(scaffold.Path);
                Assert.False(result.IsValid);
                Assert.Contains(result.Errors, error => error.Contains("invalid JSON", StringComparison.OrdinalIgnoreCase));
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [Fact]
        public static void TestDotPackageWarnsOnNugetReference()
        {
            string root = CreateTempDirectory();
            try
            {
                DotPackageScaffoldResult scaffold = new DotPackageScaffoldService().Create(new DotPackageScaffoldRequest
                {
                    Name = "GalleryModule",
                    Path = root,
                    Kind = DotPackageKind.Script,
                });
                File.AppendAllText(Path.Combine(scaffold.Path, "GalleryModule.dsm"), "\nInstall-Module Pester\n");

                DotPackageValidationResult result = new DotPackageValidationService().Validate(scaffold.Path);
                Assert.Contains(result.Warnings, warning => warning.Contains("Install-Module", StringComparison.OrdinalIgnoreCase));
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [Fact]
        public static void GetDotPackageReadsStoreStyleLayout()
        {
            string root = CreateTempDirectory();
            try
            {
                string store = Path.Combine(root, "nix", "store", "abcd-hello-dotscript-1.0.0");
                string modules = Path.Combine(store, "share", "dotshell", "Modules");
                string module = Path.Combine(modules, "HelloDotscript");
                Directory.CreateDirectory(module);
                File.WriteAllText(Path.Combine(module, "HelloDotscript.dsd"), "@{\n    RootModule = 'HelloDotscript.dsm'\n    ModuleVersion = '1.0.0'\n    Description = 'Example'\n    FunctionsToExport = @('Get-HelloDotscript')\n}\n");
                File.WriteAllText(Path.Combine(module, "HelloDotscript.dsm"), "function Get-HelloDotscript { 'hi' }\n");
                File.WriteAllText(Path.Combine(store, "share", "dotshell", "package.json"), """
                    {
                      "schemaVersion": 1,
                      "pname": "hello-dotscript",
                      "version": "1.0.0",
                      "moduleName": "HelloDotscript",
                      "kind": "script",
                      "runtimeDeps": [ "jq" ],
                      "requiredModules": [ "DotShell.Nix" ],
                      "description": "Example package"
                    }
                    """);

                var packages = new DotPackageDiscoveryService().List(new[] { modules });
                DotPackageInfo package = Assert.Single(packages);
                Assert.Equal("HelloDotscript", package.Name);
                Assert.Equal("1.0.0", package.Version);
                Assert.Equal("script", package.Kind);
                Assert.Contains("jq", package.RuntimeDeps);
                Assert.Contains("DotShell.Nix", package.RequiredModules);
                Assert.Equal("Example package", package.Description);
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        private static string CreateTempDirectory()
        {
            string path = Path.Combine(Path.GetTempPath(), "dotshell-package-tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            return path;
        }
    }
}
