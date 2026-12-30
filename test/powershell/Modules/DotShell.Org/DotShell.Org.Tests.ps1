# Copyright (c) Dot Shell contributors.
# Licensed under the MIT License.

Describe "DotShell.Org module" -Tag CI {
    It "auto-discovers Org cmdlets and aliases from the built dotsh binary" {
        $dotsh = (Get-Process -Id $PID).MainModule.FileName
        $commands = @(
            'Get-DotOrgNode',
            'org',
            'Get-DotOrgAgenda',
            'agenda',
            'Add-DotOrgCapture',
            'capture',
            'Set-DotOrgTodo',
            'Start-DotOrgClock',
            'Stop-DotOrgClock',
            'Get-DotOrgClockReport',
            'Invoke-DotOrgBabel',
            'org-babel',
            'Export-DotOrgTangle',
            'tangle',
            'Export-DotOrg',
            'org-export',
            'ConvertFrom-DotOrgTable'
        )

        foreach ($name in $commands) {
            $output = & $dotsh -NoLogo -NoProfile -Command "if (Get-Command $name -ErrorAction SilentlyContinue) { 'found' } else { 'missing' }"
            $output | Should -Be 'found' -Because "$name should auto-load from DotShell.Org"
        }
    }

    It "exports the Org cmdlets after importing DotShell.Org" {
        Import-Module DotShell.Org -ErrorAction Stop
        Get-Command Get-DotOrgNode | Should -Not -BeNullOrEmpty
        Get-Command Get-DotOrgAgenda | Should -Not -BeNullOrEmpty
        Get-Command Add-DotOrgCapture | Should -Not -BeNullOrEmpty
        Get-Command Set-DotOrgTodo | Should -Not -BeNullOrEmpty
        Get-Command Invoke-DotOrgBabel | Should -Not -BeNullOrEmpty
        Get-Command Export-DotOrgTangle | Should -Not -BeNullOrEmpty
        Get-Command Export-DotOrg | Should -Not -BeNullOrEmpty
        Get-Command ConvertFrom-DotOrgTable | Should -Not -BeNullOrEmpty
        Get-Alias org | Should -Not -BeNullOrEmpty
        Get-Alias agenda | Should -Not -BeNullOrEmpty
        Get-Alias capture | Should -Not -BeNullOrEmpty
        Get-Alias org-babel | Should -Not -BeNullOrEmpty
        Get-Alias tangle | Should -Not -BeNullOrEmpty
        Get-Alias org-export | Should -Not -BeNullOrEmpty
    }

    It "parses Org headlines into structured pipeline objects" {
        Import-Module DotShell.Org -ErrorAction Stop
        $file = Join-Path $TestDrive 'notes.org'
        @'
* TODO [#A] Write docs :nix:
SCHEDULED: <2026-12-30 Wed>
'@ | Set-Content -Path $file
        $node = Get-DotOrgNode -Path $file | Select-Object -First 1
        $node.Title | Should -Be 'Write docs'
        $node.Todo | Should -Be 'TODO'
        $node.Priority | Should -Be 'A'
        $node.Tags | Should -Contain 'nix'
    }

    It "converts Org tables into pipeline objects" {
        Import-Module DotShell.Org -ErrorAction Stop
        $rows = @(
            '| Name | Value |',
            '|------+-------|',
            '| alpha | 1 |'
        ) | ConvertFrom-DotOrgTable
        $rows[0].Name | Should -Be 'alpha'
        $rows[0].Value | Should -Be '1'
    }

    It "supports -WhatIf on mutating Org cmdlets" {
        Import-Module DotShell.Org -ErrorAction Stop
        $dir = Join-Path $TestDrive 'org'
        New-Item -ItemType Directory -Force -Path $dir | Out-Null
        $file = Join-Path $dir 'inbox.org'
        Set-Content -Path $file -Value '* TODO Keep'
        $previousDir = $env:DOTSHELL_ORG_DIR
        $previousInbox = $env:DOTSHELL_ORG_INBOX
        $env:DOTSHELL_ORG_DIR = $dir
        $env:DOTSHELL_ORG_INBOX = $file
        try {
            Add-DotOrgCapture -Template todo -Title 'WhatIf capture' -WhatIf | Should -BeNullOrEmpty
            (Get-Content -Raw $file) | Should -Not -Match 'WhatIf capture'

            Set-DotOrgTodo -Path $file -Line 1 -State DONE -WhatIf | Should -BeNullOrEmpty
            (Get-Content -Raw $file) | Should -Match '\* TODO Keep'

            Export-DotOrg -Path $file -Format Markdown -WhatIf | Should -BeNullOrEmpty
            Export-DotOrgTangle -Path $file -WhatIf | Should -BeNullOrEmpty
            Invoke-DotOrgBabel -Path $file -WhatIf | Should -BeNullOrEmpty
        }
        finally {
            $env:DOTSHELL_ORG_DIR = $previousDir
            $env:DOTSHELL_ORG_INBOX = $previousInbox
        }
    }
}
