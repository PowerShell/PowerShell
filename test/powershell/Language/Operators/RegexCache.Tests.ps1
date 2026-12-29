# Copyright (c) Microsoft Corporation.
# Licensed under the MIT License.

Describe 'Culture of cached regular expressions' -Tags 'CI' {
    It '<Operator> returns the expected result after switching from <First>' -TestCases @(
        foreach ($first in 'tr-TR', 'en-US') {
            @{ Operator = '-match'; First = $first; Run = { param($p) 'I' -match $p }; Turkish = $false; English = $true }
            @{ Operator = '-notmatch'; First = $first; Run = { param($p) 'I' -notmatch $p }; Turkish = $true; English = $false }
            @{ Operator = '-cmatch with inline IgnoreCase'; First = $first; Run = { param($p) 'I' -cmatch "(?i)$p" }; Turkish = $false; English = $true }
            @{ Operator = '-replace'; First = $first; Run = { param($p) 'I' -replace $p, 'X' }; Turkish = 'I'; English = 'X' }
            @{ Operator = '-split'; First = $first; Run = { param($p) ('aIb' -split $p) -join ',' }; Turkish = 'aIb'; English = 'a,b' }
            @{ Operator = 'switch -regex'; First = $first; Run = { param($p) switch -regex ('I') { $p { $true } default { $false } } }; Turkish = $false; English = $true }
            @{ Operator = '-split with CultureInvariant'; First = $first; Run = { param($p) ('aIb' -split $p, 0, 'CultureInvariant') -join ',' }; Turkish = 'a,b'; English = 'a,b' }
        }
    ) {
        param($Operator, $First, $Run, $Turkish, $English)

        # Each operator and priming order gets a distinct pattern with the same match.
        $pattern = "i(?#$Operator-$First)"
        $second = if ($First -eq 'tr-TR') { 'en-US' } else { 'tr-TR' }
        $original = [cultureinfo]::CurrentCulture
        try {
            foreach ($culture in $First, $second) {
                [cultureinfo]::CurrentCulture = $culture
                $expected = if ($culture -eq 'tr-TR') { $Turkish } else { $English }
                (& $Run $pattern) | Should -BeExactly $expected
            }
        }
        finally {
            [cultureinfo]::CurrentCulture = $original
        }
    }

    It 'Matches the same pattern in parallel runspaces using their own cultures' {
        $results = 'tr-TR', 'en-US' | ForEach-Object -Parallel {
            [cultureinfo]::CurrentCulture = $_
            "$_=$('I' -match 'i(?#runspace)')"
        } -UseNewRunspace

        ($results | Sort-Object) -join ',' | Should -BeExactly 'en-US=True,tr-TR=False'
    }
}

Describe 'Culture changes within a regex switch' -Tags 'CI' {
    It 'Reevaluates literal patterns when a clause changes the culture between inputs' {
        $original = [cultureinfo]::CurrentCulture
        try {
            [cultureinfo]::CurrentCulture = 'tr-TR'
            $hits = switch -Regex -CaseSensitive ('I', 'I', 'I') {
                '(?i)i(?#literal)' { [cultureinfo]::CurrentCulture.Name }
                'I' {
                    [cultureinfo]::CurrentCulture = if ([cultureinfo]::CurrentCulture.Name -eq 'tr-TR') { 'en-US' } else { 'tr-TR' }
                }
            }

            @($hits).Count | Should -Be 1
            $hits | Should -BeExactly 'en-US'
        }
        finally {
            [cultureinfo]::CurrentCulture = $original
        }
    }
}

Describe 'Literal patterns in a regex file switch' -Tags 'CI' {
    It 'Uses the culture set by a preceding clause on each line' {
        $file = Join-Path $TestDrive 'regex-culture-file.txt'
        Set-Content -LiteralPath $file -Value 'tr-TR I', 'en-US I', 'tr-TR I'
        $original = [cultureinfo]::CurrentCulture
        try {
            $hits = switch -Regex -CaseSensitive -File $file {
                '^(\S+) ' { [cultureinfo]::CurrentCulture = $Matches[1] }
                '(?i)i$(?#file-culture)' { $_ }
            }
            @($hits).Count | Should -Be 1
            $hits | Should -BeExactly 'en-US I'
        }
        finally {
            [cultureinfo]::CurrentCulture = $original
        }
    }

    It 'Does not parse an unreachable invalid literal' {
        $file = Join-Path $TestDrive 'regex-skipped-file.txt'
        Set-Content -LiteralPath $file -Value 'line', 'line'
        $hits = switch -Regex -File $file {
            '^line$' { $_; continue }
            '[' { throw 'Unreachable clause' }
        }
        $hits -join ',' | Should -BeExactly 'line,line'
    }

    It 'Still reports a reached invalid literal' {
        $file = Join-Path $TestDrive 'regex-invalid-file.txt'
        Set-Content -LiteralPath $file -Value 'line'
        $errorRecord = $null
        try {
            switch -Regex -File $file { '[' { } }
        }
        catch {
            $errorRecord = $_
        }
        $errorRecord.FullyQualifiedErrorId | Should -BeExactly 'FileReadError'
        $errorRecord.Exception.InnerException.ErrorRecord.FullyQualifiedErrorId |
            Should -BeExactly 'InvalidRegularExpression'
        $errorRecord.Exception.InnerException.InnerException |
            Should -BeOfType ([System.Text.RegularExpressions.RegexParseException])
    }

    It 'Reevaluates dynamic strings, Regex objects, and scriptblock conditions' {
        $file = Join-Path $TestDrive 'regex-dynamic-file.txt'
        Set-Content -LiteralPath $file -Value 'alpha', 'BETA'
        $condition = '^alpha$'
        $supplied = [regex]::new('^beta$', [Text.RegularExpressions.RegexOptions]::IgnoreCase)
        $hits = switch -Regex -File $file {
            $condition { "dynamic:$_"; $condition = '^BETA$' }
            $supplied { "supplied:$_" }
            { $_ -ceq 'BETA' } { "scriptblock:$_" }
        }
        $hits -join ',' | Should -BeExactly 'dynamic:alpha,dynamic:BETA,supplied:BETA,scriptblock:BETA'
    }

    It 'Reevaluates literal case sensitivity and culture across executions of the same scriptblock' {
        $file = Join-Path $TestDrive 'regex-repeat-file.txt'
        Set-Content -LiteralPath $file -Value 'I'
        $run = { switch -Regex -CaseSensitive -File $file { '(?i)^i$(?#file-repeat)' { $_ } } }
        $original = [cultureinfo]::CurrentCulture
        try {
            foreach ($culture in 'tr-TR', 'en-US', 'tr-TR') {
                [cultureinfo]::CurrentCulture = $culture
                @(& $run).Count | Should -Be ([int]($culture -eq 'en-US'))
            }
        }
        finally {
            [cultureinfo]::CurrentCulture = $original
        }
    }

    It 'Does not evaluate a literal clause for an empty file' {
        $file = Join-Path $TestDrive 'regex-empty-file.txt'
        New-Item -ItemType File -Path $file | Out-Null
        @(& { switch -Regex -File $file { '[' { throw 'Unreachable clause' } } }).Count | Should -Be 0
    }
}
