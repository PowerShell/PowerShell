# Copyright (c) Dot Shell contributors.
# Licensed under the MIT License.

Describe "DotShell.Nix module" -Tag CI {
    BeforeAll {
        Import-Module DotShell.Nix -ErrorAction Stop
    }

    It "exports the NixOS and package cmdlets" {
        Get-Command Find-DotPackage | Should -Not -BeNullOrEmpty
        Get-Command Search-NixPackage | Should -Not -BeNullOrEmpty
        Get-Command Install-DotModule | Should -Not -BeNullOrEmpty
        Get-Command Get-NixOSGeneration | Should -Not -BeNullOrEmpty
        Get-Command Invoke-NixOSRebuild | Should -Not -BeNullOrEmpty
        Get-Command Get-NixOSOption | Should -Not -BeNullOrEmpty
        Get-Command Clear-NixOSGeneration | Should -Not -BeNullOrEmpty
        Get-Command Optimize-NixStore | Should -Not -BeNullOrEmpty
    }

    It "refuses imperative installs when DOTSHELL_ALLOW_IMPERATIVE_INSTALL=0" {
        $previous = $env:DOTSHELL_ALLOW_IMPERATIVE_INSTALL
        $env:DOTSHELL_ALLOW_IMPERATIVE_INSTALL = '0'
        try {
            $failed = $false
            try {
                Install-DotModule -Name 'nixpkgs#hello' -ErrorAction Stop
            }
            catch {
                $failed = $true
                $_.Exception.Message | Should -Match 'DOTSHELL_ALLOW_IMPERATIVE_INSTALL=0'
            }
            $failed | Should -BeTrue
        }
        finally {
            if ($null -eq $previous) {
                Remove-Item env:DOTSHELL_ALLOW_IMPERATIVE_INSTALL -ErrorAction SilentlyContinue
            }
            else {
                $env:DOTSHELL_ALLOW_IMPERATIVE_INSTALL = $previous
            }
        }
    }

    It "supports -WhatIf on destructive NixOS maintenance cmdlets" {
        Clear-NixOSGeneration -WhatIf | Should -BeNullOrEmpty
        Optimize-NixStore -WhatIf | Should -BeNullOrEmpty
        Invoke-NixOSRebuild -Action dry-build -WhatIf | Should -BeNullOrEmpty
    }
}
