// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.ObjectModel;
using System.Management.Automation;
using System.Management.Automation.Runspaces;
using BenchmarkDotNet.Attributes;
using MicroBenchmarks;

namespace Engine
{
    [MemoryDiagnoser]
    [BenchmarkCategory(Categories.Engine, Categories.Public)]
    public class ParameterBinding
    {
        private Runspace runspace;
        private Runspace previousRunspace;
        private ScriptBlock scriptBlock;

        [Params("Named", "Alias", "BooleanArray", "PipelineByPropertyName", "Defaults")]
        public string Scenario { get; set; }

        [GlobalSetup]
        public void Setup()
        {
            previousRunspace = Runspace.DefaultRunspace;
            runspace = RunspaceFactory.CreateRunspace(InitialSessionState.CreateDefault2());
            runspace.Open();
            Runspace.DefaultRunspace = runspace;

            using var setup = PowerShell.Create();
            setup.Runspace = runspace;
            setup.AddScript(@"
                $ErrorActionPreference = 'Stop'
                function Invoke-Named {
                    [CmdletBinding()]
                    param([int] $First, [Alias('Last')][int] $Second)
                    $First + $Second
                }
                function Invoke-BooleanArray {
                    [CmdletBinding()]
                    param([bool[]] $Value)
                    $Value.Count
                }
                function Invoke-Pipeline {
                    [CmdletBinding(DefaultParameterSetName = 'Number')]
                    param(
                        [Parameter(ValueFromPipelineByPropertyName, ParameterSetName = 'Number')]
                        [int] $Number,
                        [Parameter(ValueFromPipelineByPropertyName, ParameterSetName = 'Text')]
                        [string] $Text
                    )
                    process { $Number }
                }
                function Invoke-Default {
                    [CmdletBinding()]
                    param(
                        [Parameter(ValueFromPipelineByPropertyName)]
                        [int] $Number = 7,
                        [Parameter(ValueFromPipelineByPropertyName)]
                        [int] $Other
                    )
                    process { $Number }
                }
                $numbers = 0, 1, -1
                $records = [pscustomobject]@{ Number = 1 }, [pscustomobject]@{ Number = '2' }
                $defaults = [pscustomobject]@{ Number = 1 }, [pscustomobject]@{ Other = 2 }
            ").Invoke();
            if (setup.HadErrors)
            {
                throw new InvalidOperationException(setup.Streams.Error[0].ToString());
            }

            string invocation = Scenario switch
            {
                "Named" => "Invoke-Named -First 1 -Second 2",
                "Alias" => "Invoke-Named -First 1 -Last 2",
                "BooleanArray" => "Invoke-BooleanArray -Value $numbers",
                "PipelineByPropertyName" => "$records | Invoke-Pipeline",
                "Defaults" => "$defaults | Invoke-Default",
                _ => throw new InvalidOperationException($"Unknown scenario: {Scenario}"),
            };
            scriptBlock = ScriptBlock.Create($"for ($i = 0; $i -lt 100; $i++) {{ {invocation} }}");
            var results = Invoke();
            int expectedCount = Scenario == "PipelineByPropertyName" || Scenario == "Defaults" ? 200 : 100;
            if (results.Count != expectedCount)
            {
                throw new InvalidOperationException($"Expected {expectedCount} results, got {results.Count}.");
            }

            for (int i = 0; i < results.Count; i++)
            {
                int expected = Scenario switch
                {
                    "PipelineByPropertyName" => (i % 2) + 1,
                    "Defaults" => i % 2 == 0 ? 1 : 7,
                    _ => 3,
                };
                if (!Equals(expected, results[i].BaseObject))
                {
                    throw new InvalidOperationException($"Expected {expected}, got {results[i]}.");
                }
            }
        }

        [Benchmark(OperationsPerInvoke = 100)]
        public Collection<PSObject> Invoke()
        {
            return scriptBlock.Invoke();
        }

        [GlobalCleanup]
        public void Cleanup()
        {
            Runspace.DefaultRunspace = previousRunspace;
            runspace.Dispose();
        }
    }
}
