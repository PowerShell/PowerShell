# Copyright (c) Microsoft Corporation.
# Licensed under the MIT License.

Describe 'ConvertFrom-Json -AsList feature discovery' -tags "CI" {
    It 'Discovers the experimental feature from the module manifest' {
        $featureName = 'Microsoft.PowerShell.Utility.ConvertFromJsonAsList'
        $feature = Get-ExperimentalFeature -Name $featureName
        $feature | Should -Not -BeNullOrEmpty
        $feature.Name | Should -BeExactly $featureName
        $feature.Enabled | Should -Be ([ExperimentalFeature]::IsEnabled($featureName))
        Split-Path -Leaf $feature.Source | Should -BeExactly 'Microsoft.PowerShell.Utility.psd1'
    }

    It 'Exposes the AsList parameter only when the feature is enabled' {
        $isEnabled = [ExperimentalFeature]::IsEnabled('Microsoft.PowerShell.Utility.ConvertFromJsonAsList')
        $command = Get-Command -Name ConvertFrom-Json
        $command.Parameters.ContainsKey('AsList') | Should -Be $isEnabled
    }

    It 'Rejects -AsList when the feature is disabled' {
        if ([ExperimentalFeature]::IsEnabled('Microsoft.PowerShell.Utility.ConvertFromJsonAsList')) {
            Set-ItResult -Skipped -Because 'The experimental feature is enabled.'
            return
        }

        { '[]' | ConvertFrom-Json -AsList } | Should -Throw -ErrorId 'NamedParameterNotFound,Microsoft.PowerShell.Commands.ConvertFromJsonCommand'
    }

    It 'Accepts -AsList when the feature is enabled' {
        if (-not [ExperimentalFeature]::IsEnabled('Microsoft.PowerShell.Utility.ConvertFromJsonAsList')) {
            Set-ItResult -Skipped -Because 'The experimental feature is disabled.'
            return
        }

        $result = '[]' | ConvertFrom-Json -AsList -NoEnumerate
        $result -is [System.Collections.Generic.List[object]] | Should -BeTrue
    }
}

Describe 'ConvertFrom-Json -AsList' -tags "CI" {
    BeforeAll {
        $originalDefaultParameterValues = $PSDefaultParameterValues.Clone()
        $PSDefaultParameterValues['It:Skip'] = -not [ExperimentalFeature]::IsEnabled('Microsoft.PowerShell.Utility.ConvertFromJsonAsList')
    }

    AfterAll {
        $global:PSDefaultParameterValues = $originalDefaultParameterValues
    }

    It 'Converts JSON arrays to List[object]' {
        $json = '{"a":[1,2,3]}' | ConvertFrom-Json -AsList
        $json.a -is [System.Collections.Generic.List[object]] | Should -BeTrue
        $json.a.Add(4) | Out-Null
        $json.a.Count | Should -Be 4
        $json.a[3] | Should -Be 4
    }

    It 'Converts nested JSON arrays to List[object]' {
        $json = '{"a":[[1,2],[3,4]]}' | ConvertFrom-Json -AsList
        $json.a -is [System.Collections.Generic.List[object]] | Should -BeTrue
        $json.a[0] -is [System.Collections.Generic.List[object]] | Should -BeTrue
        $json.a[1] -is [System.Collections.Generic.List[object]] | Should -BeTrue
        $json.a[0].Add(5) | Out-Null
        $json.a[0].Count | Should -Be 3
    }

    It 'Converts arrays inside objects that are array elements to List[object]' {
        $json = '[{"a":[1,2]},{"b":[]}]' | ConvertFrom-Json -AsList -NoEnumerate
        $json -is [System.Collections.Generic.List[object]] | Should -BeTrue
        $json[0].a -is [System.Collections.Generic.List[object]] | Should -BeTrue
        $json[0].a.Add(3) | Out-Null
        $json[0].a.Count | Should -Be 3
        $json[1].b -is [System.Collections.Generic.List[object]] | Should -BeTrue
        $json[1].b.Count | Should -Be 0
    }

    It 'Converts empty arrays to List[object]' {
        $json = '{"a":[]}' | ConvertFrom-Json -AsList
        $json.a -is [System.Collections.Generic.List[object]] | Should -BeTrue
        $json.a.Count | Should -Be 0
        $json.a.Add(1) | Out-Null
        $json.a.Count | Should -Be 1

        $topLevel = '[]' | ConvertFrom-Json -AsList -NoEnumerate
        $topLevel -is [System.Collections.Generic.List[object]] | Should -BeTrue
        $topLevel.Count | Should -Be 0
    }

    It 'Converts top-level JSON arrays to List[object] with NoEnumerate' {
        $json = '[1,2,3]' | ConvertFrom-Json -AsList -NoEnumerate
        $json -is [System.Collections.Generic.List[object]] | Should -BeTrue
        $json.Count | Should -Be 3
    }

    It 'Returns hashtables for objects and List[object] for arrays with AsHashtable' {
        $json = '{"a":[1,2],"b":{"c":[3,4]}}' | ConvertFrom-Json -AsList -AsHashtable
        $json -is [Hashtable] | Should -BeTrue
        $json.a -is [System.Collections.Generic.List[object]] | Should -BeTrue
        $json.b -is [Hashtable] | Should -BeTrue
        $json.b.c -is [System.Collections.Generic.List[object]] | Should -BeTrue
    }

    It 'Converts nested and empty arrays to List[object] with AsHashtable' {
        $json = '{"a":[[1,2],[3,4]],"b":{"c":[]}}' | ConvertFrom-Json -AsList -AsHashtable
        $json.a -is [System.Collections.Generic.List[object]] | Should -BeTrue
        $json.a[0] -is [System.Collections.Generic.List[object]] | Should -BeTrue
        $json.a[0].Add(5) | Out-Null
        $json.a[0].Count | Should -Be 3
        $json.b.c -is [System.Collections.Generic.List[object]] | Should -BeTrue
        $json.b.c.Count | Should -Be 0
    }

    It 'Ignores comments in arrays' {
        $json = '[1, /* comment */ 2]' | ConvertFrom-Json -AsList -NoEnumerate
        $json -is [System.Collections.Generic.List[object]] | Should -BeTrue
        $json.Count | Should -Be 2
        $json[0] | Should -Be 1
        $json[1] | Should -Be 2
    }

    It 'Round trips with ConvertTo-Json' {
        '{"a":[1,2],"b":[[3,4]]}' | ConvertFrom-Json -AsList | ConvertTo-Json -Compress | Should -Be '{"a":[1,2],"b":[[3,4]]}'
    }

    It 'Still returns fixed-size arrays without AsList' {
        $json = '{"a":[1,2],"b":[{"c":[[3,4]]}],"d":[]}' | ConvertFrom-Json
        $json.a -is [object[]] | Should -BeTrue
        $json.a -is [System.Collections.Generic.List[object]] | Should -BeFalse
        $json.b -is [object[]] | Should -BeTrue
        $json.b[0].c -is [object[]] | Should -BeTrue
        $json.b[0].c[0] -is [object[]] | Should -BeTrue
        $json.d -is [object[]] | Should -BeTrue
        $json.d.Count | Should -Be 0
    }
}
