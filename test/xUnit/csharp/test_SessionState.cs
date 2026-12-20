// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management.Automation;
using System.Management.Automation.Host;
using System.Management.Automation.Internal;
using System.Management.Automation.Internal.Host;
using System.Management.Automation.Runspaces;
using System.Reflection;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.PowerShell;
using Xunit;

namespace PSTests.Parallel
{
    public class SessionStateTests
    {
        [SkippableFact]
        public void TestDrives()
        {
            Skip.IfNot(Platform.IsWindows);
            CultureInfo currentCulture = CultureInfo.CurrentCulture;
            PSHost hostInterface = new DefaultHost(currentCulture, currentCulture);
            InitialSessionState iss = InitialSessionState.CreateDefault2();
            AutomationEngine engine = new AutomationEngine(hostInterface, iss);
            ExecutionContext executionContext = new ExecutionContext(engine, hostInterface, iss);
            SessionStateInternal sessionState = new SessionStateInternal(executionContext);
            Collection<PSDriveInfo> drives = sessionState.Drives(null);
            Assert.NotNull(drives);
        }

        [Fact]
        public void TestAnalyzeAssemblyReturnsCmdletsAndProvidersWhenCached()
        {
            // A fresh assembly keeps the static analysis cache isolated from other tests.
            Assembly assembly = CompileFixtureAssembly();

            // The first call analyzes the assembly, the second is served from the cache.
            for (int call = 0; call < 2; call++)
            {
                PSSnapInHelpers.AnalyzePSSnapInAssembly(
                    assembly,
                    "Fixture",
                    psSnapInInfo: null,
                    moduleInfo: null,
                    out Dictionary<string, SessionStateCmdletEntry> cmdlets,
                    out _,
                    out Dictionary<string, SessionStateProviderEntry> providers,
                    out _);

                Assert.Equal("Get-Fixture", Assert.Single(cmdlets).Key);
                Assert.NotNull(providers);
                Assert.Equal("Fixture", Assert.Single(providers).Key);
            }
        }

        private static Assembly CompileFixtureAssembly()
        {
            const string source = @"
using System.Management.Automation;
using System.Management.Automation.Provider;

[Cmdlet(""Get"", ""Fixture"")]
public class GetFixtureCommand : PSCmdlet { }

[CmdletProvider(""Fixture"", ProviderCapabilities.None)]
public class FixtureProvider : CmdletProvider { }
";
            var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))
                .Split(Path.PathSeparator)
                .Select(path => Microsoft.CodeAnalysis.MetadataReference.CreateFromFile(path));
            var compilation = CSharpCompilation.Create(
                Path.GetRandomFileName(),
                new[] { CSharpSyntaxTree.ParseText(source) },
                references,
                new CSharpCompilationOptions(Microsoft.CodeAnalysis.OutputKind.DynamicallyLinkedLibrary));

            using var stream = new MemoryStream();
            var result = compilation.Emit(stream);
            Assert.True(result.Success, string.Join(Environment.NewLine, result.Diagnostics));
            return Assembly.Load(stream.ToArray());
        }
    }
}
