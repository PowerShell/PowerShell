# Copyright (c) Dot Shell contributors.
# Licensed under the MIT License.

Describe "DotShell.Edit module" -Tag CI {
    It "auto-discovers editor cmdlets and aliases from the built dotsh binary" {
        $dotsh = (Get-Process -Id $PID).MainModule.FileName
        $commands = @(
            'Edit-DotFile',
            'edit',
            'ed',
            'Format-DotFile',
            'Find-DotFile',
            'ff',
            'Search-DotText',
            'fg'
        )

        foreach ($name in $commands) {
            $output = & $dotsh -NoLogo -NoProfile -Command "if (Get-Command $name -ErrorAction SilentlyContinue) { 'found' } else { 'missing' }"
            $output | Should -Be 'found' -Because "$name should auto-load from DotShell.Edit"
        }
    }

    It "exports the editor cmdlets after importing DotShell.Edit" {
        Import-Module DotShell.Edit -ErrorAction Stop
        Get-Command Edit-DotFile | Should -Not -BeNullOrEmpty
        Get-Command Format-DotFile | Should -Not -BeNullOrEmpty
        Get-Command Find-DotFile | Should -Not -BeNullOrEmpty
        Get-Command Search-DotText | Should -Not -BeNullOrEmpty
        Get-Alias edit | Should -Not -BeNullOrEmpty
        Get-Alias ed | Should -Not -BeNullOrEmpty
        Get-Alias ff | Should -Not -BeNullOrEmpty
        Get-Alias fg | Should -Not -BeNullOrEmpty
    }

    It "emits structured find results that expose Path and FullName" {
        Import-Module DotShell.Edit -ErrorAction Stop
        $work = Join-Path $TestDrive 'find'
        New-Item -ItemType Directory -Force -Path $work | Out-Null
        Set-Content -Path (Join-Path $work 'sample.nix') -Value '{ }'
        $match = Find-DotFile -Path $work -Pattern 'sample' -Extension nix | Select-Object -First 1
        $match.Path | Should -Match 'sample\.nix'
        $match.FullName | Should -Match 'sample\.nix'
    }

    It "supports -WhatIf on Format-DotFile" {
        Import-Module DotShell.Edit -ErrorAction Stop
        $file = Join-Path $TestDrive 'format.nix'
        Set-Content -Path $file -Value '{ }'
        $result = Format-DotFile -Path $file -WhatIf
        $result.Path | Should -Match 'format\.nix'
        $result.Success | Should -BeTrue
    }
}
