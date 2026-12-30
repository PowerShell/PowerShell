# Copyright (c) Dot Shell contributors.
# Licensed under the MIT License.

Describe "Dot Shell rebrand" -Tag CI {
    BeforeAll {
        $script:Dotsh = (Get-Process -Id $PID).MainModule.FileName
        $script:Work = Join-Path $TestDrive 'rebrand'
        New-Item -ItemType Directory -Force -Path $script:Work | Out-Null
    }

    It "reports Dot Shell branding from --version" {
        $output = & $script:Dotsh -NoLogo -NoProfile -Version
        $output | Should -Match 'Dot Shell'
    }

    It "executes a .ds script" {
        $scriptPath = Join-Path $script:Work 'hello.ds'
        Set-Content -Path $scriptPath -Value "'ds-ok'"
        $result = & $script:Dotsh -NoLogo -NoProfile -File $scriptPath
        $result | Should -Be 'ds-ok'
    }

    It "imports a .dsm module with a .dsd manifest" {
        $moduleDir = Join-Path $script:Work 'SampleModule'
        New-Item -ItemType Directory -Force -Path $moduleDir | Out-Null
        Set-Content -Path (Join-Path $moduleDir 'SampleModule.dsm') -Value @'
function Get-SampleGreeting { 'from-dsm' }
Export-ModuleMember -Function Get-SampleGreeting
'@
        Set-Content -Path (Join-Path $moduleDir 'SampleModule.dsd') -Value @'
@{
    RootModule = 'SampleModule.dsm'
    ModuleVersion = '1.0.0'
    FunctionsToExport = @('Get-SampleGreeting')
}
'@
        $result = & $script:Dotsh -NoLogo -NoProfile -Command "Import-Module '$moduleDir/SampleModule.dsd'; Get-SampleGreeting"
        $result | Should -Be 'from-dsm'
    }

    It "still executes legacy .ps1 scripts" {
        $scriptPath = Join-Path $script:Work 'legacy.ps1'
        Set-Content -Path $scriptPath -Value "'ps1-ok'"
        $result = & $script:Dotsh -NoLogo -NoProfile -File $scriptPath
        $result | Should -Be 'ps1-ok'
    }

    It "merges DOTSHELL_MODULE_PATH into PSModulePath" {
        $moduleRoot = Join-Path $script:Work 'extra-modules'
        New-Item -ItemType Directory -Force -Path $moduleRoot | Out-Null
        $output = & $script:Dotsh -NoLogo -NoProfile -Command "`$env:DOTSHELL_MODULE_PATH='$moduleRoot'; `$env:PSModulePath"
        # The running process already started; start a fresh process with the env var set.
        $env:DOTSHELL_MODULE_PATH = $moduleRoot
        try {
            $fresh = & $script:Dotsh -NoLogo -NoProfile -Command '$env:PSModulePath'
            $fresh | Should -Match ([regex]::Escape($moduleRoot))
        }
        finally {
            Remove-Item env:DOTSHELL_MODULE_PATH -ErrorAction SilentlyContinue
        }
    }

    It "uses Dot Shell XDG config paths" {
        $config = [System.Management.Automation.Platform].GetField('ConfigDirectory', 'NonPublic,Static').GetValue($null)
        $config | Should -Match 'dotshell'
        $cache = [System.Management.Automation.Platform].GetField('CacheDirectory', 'NonPublic,Static').GetValue($null)
        $cache | Should -Match 'dotshell'
    }

    It "keeps telemetry disabled" {
        $canSend = & $script:Dotsh -NoLogo -NoProfile -Command '[Microsoft.PowerShell.Telemetry.ApplicationInsightsTelemetry]::CanSendTelemetry'
        $canSend | Should -Be 'False'
        $cache = [System.Management.Automation.Platform].GetField('CacheDirectory', 'NonPublic,Static').GetValue($null)
        Test-Path (Join-Path $cache 'telemetry.uuid') | Should -BeFalse
    }

    It "exposes the default Dot Shell prompt" {
        $prompt = & $script:Dotsh -NoLogo -NoProfile -Command 'prompt'
        $prompt | Should -Match '^(\[nix\] )?DS '
    }
}
