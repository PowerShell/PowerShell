# Copyright (c) Microsoft Corporation.
# Licensed under the MIT License.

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
        $json = '{"a":[1,2]}' | ConvertFrom-Json
        $json.a -is [object[]] | Should -BeTrue
        $json.a -is [System.Collections.Generic.List[object]] | Should -BeFalse
    }
}
