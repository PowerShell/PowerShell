# Copyright (c) Dot Shell contributors.
# Licensed under the MIT License.

Describe "DotShell.Docs module" -Tag CI {
    BeforeAll {
        Import-Module DotShell.Docs -ErrorAction Stop
    }

    It "is auto-discovered from the built dotsh module path" {
        $module = Get-Module -ListAvailable -Name DotShell.Docs | Select-Object -First 1
        $module | Should -Not -BeNullOrEmpty
        $module.Path | Should -Match 'DotShell\.Docs'
    }

    It "exports docset cmdlets and aliases" {
        Get-Command Get-DotDocset | Should -Not -BeNullOrEmpty
        Get-Command Find-DotDocset | Should -Not -BeNullOrEmpty
        Get-Command Install-DotDocset | Should -Not -BeNullOrEmpty
        Get-Command Uninstall-DotDocset | Should -Not -BeNullOrEmpty
        Get-Command Search-DotDoc | Should -Not -BeNullOrEmpty
        Get-Command doc | Should -Not -BeNullOrEmpty
        Get-Command sdoc | Should -Not -BeNullOrEmpty
        Get-Command Open-DotDoc | Should -Not -BeNullOrEmpty
        Get-Command odoc | Should -Not -BeNullOrEmpty
        Get-Command New-DotDocset | Should -Not -BeNullOrEmpty
        Get-Command mkdocset | Should -Not -BeNullOrEmpty
    }

    It "searches and opens a fixture docset through the pipeline" {
        $root = Join-Path $TestDrive 'docsets'
        $bundle = Join-Path $root 'Nix.docset'
        $docs = Join-Path $bundle 'Contents/Resources/Documents'
        New-Item -ItemType Directory -Force -Path $docs | Out-Null
        @'
<?xml version="1.0" encoding="UTF-8"?>
<plist version="1.0">
<dict>
  <key>CFBundleName</key><string>Nix</string>
  <key>CFBundleIdentifier</key><string>nix</string>
  <key>DocSetPlatformFamily</key><string>nix</string>
</dict>
</plist>
'@ | Set-Content -Path (Join-Path $bundle 'Contents/Info.plist')
        @'
<html><body><h1>mkDerivation</h1><p>Build a derivation.</p></body></html>
'@ | Set-Content -Path (Join-Path $docs 'mkDerivation.html')

        $index = Join-Path $bundle 'Contents/Resources/docSet.dsidx'
        @"
CREATE TABLE searchIndex(id INTEGER PRIMARY KEY, name TEXT, type TEXT, path TEXT);
INSERT INTO searchIndex(name, type, path) VALUES ('mkDerivation', 'Function', 'mkDerivation.html');
"@ | sqlite3 $index

        $previous = $env:DOTSHELL_DOCSET_PATH
        $env:DOTSHELL_DOCSET_PATH = $root
        try {
            $hit = Search-DotDoc 'mkDerivation' -Docset Nix | Select-Object -First 1
            $hit.Name | Should -Be 'mkDerivation'
            $text = $hit | Open-DotDoc -Plain
            $text | Should -Match 'MKDERIVATION'
        }
        finally {
            if ($null -eq $previous) {
                Remove-Item env:DOTSHELL_DOCSET_PATH -ErrorAction SilentlyContinue
            }
            else {
                $env:DOTSHELL_DOCSET_PATH = $previous
            }
        }
    }

    It "supports -WhatIf on New-DotDocset" {
        New-DotDocset -Url 'https://docs.example.com/guide/' -Name 'Example' -WhatIf | Should -BeNullOrEmpty
    }

    It "requires Url and Name for New-DotDocset" {
        $command = Get-Command New-DotDocset
        ($command.Parameters['Url'].Attributes | Where-Object { $_ -is [System.Management.Automation.ParameterAttribute] }).Mandatory | Should -Contain $true
        ($command.Parameters['Name'].Attributes | Where-Object { $_ -is [System.Management.Automation.ParameterAttribute] }).Mandatory | Should -Contain $true
    }

    It "refuses default-store New-DotDocset when imperative installs are disabled" {
        $previous = $env:DOTSHELL_ALLOW_IMPERATIVE_INSTALL
        $env:DOTSHELL_ALLOW_IMPERATIVE_INSTALL = '0'
        try {
            $failed = $false
            try {
                New-DotDocset -Url 'https://docs.example.com/guide/' -Name 'Example' -ErrorAction Stop
            }
            catch {
                $failed = $true
                $_.Exception.Message | Should -Match 'DOTSHELL_ALLOW_IMPERATIVE_INSTALL=0'
                $_.Exception.Message | Should -Match 'OutputPath'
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

    It "allows New-DotDocset -OutputPath when imperative installs are disabled" {
        $previous = $env:DOTSHELL_ALLOW_IMPERATIVE_INSTALL
        $env:DOTSHELL_ALLOW_IMPERATIVE_INSTALL = '0'
        try {
            New-DotDocset -Url 'https://docs.example.com/guide/' -Name 'Example' -OutputPath $TestDrive -WhatIf |
                Should -BeNullOrEmpty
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
}
