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
        Get-Command New-DotPackage | Should -Not -BeNullOrEmpty
        Get-Command Test-DotPackage | Should -Not -BeNullOrEmpty
        Get-Command Get-DotPackage | Should -Not -BeNullOrEmpty
    }

    It "scaffolds, validates, and lists a Dot Shell package" {
        $root = Join-Path $TestDrive 'packages'
        New-Item -ItemType Directory -Path $root | Out-Null
        $created = New-DotPackage -Name 'PesterHello' -Path $root -Kind Script -Version '0.2.0'
        $created.Name | Should -Be 'PesterHello'
        Test-Path (Join-Path $created.Path 'PesterHello.dsd') | Should -BeTrue
        $validation = Test-DotPackage -Path $created.Path
        $validation.IsValid | Should -BeTrue

        $storeModules = Join-Path $TestDrive 'share/dotshell/Modules'
        $moduleDir = Join-Path $storeModules 'PesterHello'
        New-Item -ItemType Directory -Path $moduleDir | Out-Null
        Copy-Item (Join-Path $created.Path '*') $moduleDir -Recurse
        $listed = @(Get-DotPackage -ModulePath $storeModules)
        $listed.Name | Should -Contain 'PesterHello'
    }

    It "supports -WhatIf on New-DotPackage" {
        $root = Join-Path $TestDrive 'whatif'
        New-DotPackage -Name 'WhatIfPack' -Path $root -WhatIf | Should -BeNullOrEmpty
        Test-Path (Join-Path $root 'WhatIfPack') | Should -BeFalse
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
