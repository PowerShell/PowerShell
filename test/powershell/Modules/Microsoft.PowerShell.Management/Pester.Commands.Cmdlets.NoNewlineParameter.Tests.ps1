# Copyright (c) Microsoft Corporation.
# Licensed under the MIT License.

# Tests related to TFS item 1370133 [PSUpgrade] Need -NoNewline parameter on Out-File, Add-Content and Set-Content
# Connect request https://connect.microsoft.com/PowerShell/feedback/details/524739/need-nonewline-parameter-on-out-file-add-content-and-set-content

Describe "Tests for -NoNewline parameter of Out-File, Add-Content and Set-Content" -tags "Feature" {

    BeforeAll {
        $nl = [Environment]::NewLine
    }

    It "NoNewline parameter works on Out-File" {
         $temp = "${TESTDRIVE}/test1.txt"
         1..5 | Out-File $temp -Encoding 'ASCII' -NoNewline
         (Get-Content $temp -AsByteStream).Count | Should -Be 5
    }

    It "NoNewline parameter works on Set-Content" {
         $temp = "${TESTDRIVE}/test2.txt"
         Set-Content -Path $temp -Value 'a','b','c' -Encoding 'ASCII' -NoNewline
         (Get-Content $temp -AsByteStream).Count | Should -Be 3
    }

    It "NoNewline parameter works on Add-Content" {
         $temp = "${TESTDRIVE}/test3.txt"
         $temp = New-TemporaryFile
         1..9 | ForEach-Object {Add-Content -Path $temp -Value $_ -Encoding 'ASCII' -NoNewline}
         (Get-Content $temp -AsByteStream).Count | Should -Be 9
    }

    It "NoLastNewline parameter works on Set-Content" {
        $temp = "${TESTDRIVE}/test-nolastnewline-set.txt"
        Set-Content -Path $temp -Value 'a', 'b', 'c' -Encoding utf8NoBOM -NoLastNewline
        [System.IO.File]::ReadAllText($temp) | Should -BeExactly "a${nl}b${nl}c"
    }

    It "NoLastNewline keeps the separator before an empty record in Set-Content" {
        $temp = "${TESTDRIVE}/test-nolastnewline-empty.txt"
        Set-Content -Path $temp -Value @('a', '') -Encoding utf8NoBOM -NoLastNewline
        [System.IO.File]::ReadAllText($temp) | Should -BeExactly "a${nl}"
    }

    It "NoLastNewline leaves a CRLF that is part of the data unchanged in Set-Content" {
        $temp = "${TESTDRIVE}/test-nolastnewline-crlf.txt"
        Set-Content -Path $temp -Value "a`r`n" -Encoding utf8NoBOM -NoLastNewline
        ([System.IO.File]::ReadAllBytes($temp) -join ',') | Should -Be '97,13,10'
    }

    It "NoLastNewline works with piped input to Set-Content" {
        $temp = "${TESTDRIVE}/test-nolastnewline-pipeline.txt"
        'a', 'b' | Set-Content -Path $temp -Encoding utf8NoBOM -NoLastNewline
        [System.IO.File]::ReadAllText($temp) | Should -BeExactly "a${nl}b"
    }

    It "NoLastNewline parameter works on Add-Content" {
        $temp = "${TESTDRIVE}/test-nolastnewline-add.txt"
        Add-Content -Path $temp -Value 'a', 'b' -Encoding utf8NoBOM -NoLastNewline
        [System.IO.File]::ReadAllText($temp) | Should -BeExactly "a${nl}b"
    }

    It "NoLastNewline works with piped input to Add-Content" {
        $temp = "${TESTDRIVE}/test-nolastnewline-add-pipeline.txt"
        'a', 'b' | Add-Content -Path $temp -Encoding utf8NoBOM -NoLastNewline
        [System.IO.File]::ReadAllText($temp) | Should -BeExactly "a${nl}b"
    }

    It "Set-Content throws when NoNewline and NoLastNewline are used together" {
        $temp = "${TESTDRIVE}/test-nolastnewline-both.txt"
        { Set-Content -Path $temp -Value 'a' -NoNewline -NoLastNewline -ErrorAction Stop } |
            Should -Throw -ErrorId "MutuallyExclusiveNewlineParameters,Microsoft.PowerShell.Commands.SetContentCommand"
    }

    It "Add-Content throws when NoNewline and NoLastNewline are used together" {
        $temp = "${TESTDRIVE}/test-nolastnewline-both-add.txt"
        { Add-Content -Path $temp -Value 'a' -NoNewline -NoLastNewline -ErrorAction Stop } |
            Should -Throw -ErrorId "MutuallyExclusiveNewlineParameters,Microsoft.PowerShell.Commands.AddContentCommand"
    }

    It "Set-Content allows NoNewline:`$false with NoLastNewline" {
        $temp = "${TESTDRIVE}/test-nolastnewline-false-set.txt"
        Set-Content -Path $temp -Value 'a', 'b' -Encoding utf8NoBOM -NoNewline:$false -NoLastNewline
        [System.IO.File]::ReadAllText($temp) | Should -BeExactly "a${nl}b"
    }

    It "NoLastNewline does not duplicate the previous record when conversion throws" {
        $temp = "${TESTDRIVE}/test-nolastnewline-conversion.txt"
        Add-Type -TypeDefinition 'public class NoLastNewlineThrowingString { public override string ToString() { throw new System.InvalidOperationException("boom"); } }'
        $bad = [NoLastNewlineThrowingString]::new()
        'a', $bad | Set-Content -Path $temp -Encoding utf8NoBOM -NoLastNewline -ErrorAction SilentlyContinue
        [System.IO.File]::ReadAllText($temp) | Should -BeExactly 'a'
    }
}
