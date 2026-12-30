# Copyright (c) Dot Shell contributors.
# Licensed under the MIT License.

Describe "DotShell.Archive module" -Tag CI {
    BeforeAll {
        Import-Module DotShell.Archive -ErrorAction Stop
    }

    It "exports the archive cmdlets" {
        Get-Command Save-DotWebArchive | Should -Not -BeNullOrEmpty
        Get-Command Get-DotWebArchive | Should -Not -BeNullOrEmpty
        Get-Command Search-DotWebArchive | Should -Not -BeNullOrEmpty
        Get-Command Export-DotWebArchive | Should -Not -BeNullOrEmpty
        Get-Command Test-DotWebArchive | Should -Not -BeNullOrEmpty
        Get-Command Get-DotWaybackSnapshot | Should -Not -BeNullOrEmpty
        Get-Command Submit-DotWaybackUrl | Should -Not -BeNullOrEmpty
        Get-Command Save-DotMediaArchive | Should -Not -BeNullOrEmpty
        Get-Command Get-DotMediaArchive | Should -Not -BeNullOrEmpty
        Get-Command Test-DotMediaArchive | Should -Not -BeNullOrEmpty
        Get-Command Get-DotDiscDrive | Should -Not -BeNullOrEmpty
        Get-Command Get-DotDiscTitle | Should -Not -BeNullOrEmpty
        Get-Command Save-DotDiscArchive | Should -Not -BeNullOrEmpty
    }

    It "exports archive aliases" {
        Get-Command warc | Should -Not -BeNullOrEmpty
        Get-Command archive-site | Should -Not -BeNullOrEmpty
        Get-Command ls-warc | Should -Not -BeNullOrEmpty
        Get-Command archive-media | Should -Not -BeNullOrEmpty
        Get-Command archive-video | Should -Not -BeNullOrEmpty
        Get-Command archive-audio | Should -Not -BeNullOrEmpty
        Get-Command archive-gallery | Should -Not -BeNullOrEmpty
        Get-Command archive-stream | Should -Not -BeNullOrEmpty
        Get-Command ls-disc | Should -Not -BeNullOrEmpty
        Get-Command rip-disc | Should -Not -BeNullOrEmpty
        Get-Command rip-dvd | Should -Not -BeNullOrEmpty
        Get-Command rip-bluray | Should -Not -BeNullOrEmpty
        Get-Command rip-cd | Should -Not -BeNullOrEmpty
    }

    It "validates required parameters" {
        { Save-DotWebArchive } | Should -Throw
        { Save-DotMediaArchive } | Should -Throw
        { Get-DotWebArchive } | Should -Throw
        { Test-DotMediaArchive } | Should -Throw
        { Submit-DotWaybackUrl } | Should -Throw
    }

    It "supports -WhatIf on mutating archive cmdlets" {
        Save-DotWebArchive -Url 'https://example.com/' -WhatIf | Should -BeNullOrEmpty
        Save-DotMediaArchive -Url 'https://example.com/watch' -WhatIf | Should -BeNullOrEmpty
        Save-DotDiscArchive -Drive '/dev/sr0' -WhatIf | Should -BeNullOrEmpty
        Submit-DotWaybackUrl -Url 'https://example.com/' -WhatIf | Should -BeNullOrEmpty
    }
}
