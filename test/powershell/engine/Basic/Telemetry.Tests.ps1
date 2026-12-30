# Copyright (c) Microsoft Corporation.
# Licensed under the MIT License.

# Verify that this build never collects, stores, or transmits telemetry.

Describe "Telemetry is fully removed" -Tag CI {
    BeforeAll {
        $cacheDir = [System.Management.Automation.Platform].GetField("CacheDirectory", "NonPublic,Static").GetValue($null)
        $uuidPath = Join-Path -Path $cacheDir -ChildPath telemetry.uuid
        $uuidFileExists = Test-Path -Path $uuidPath
        if ($uuidFileExists) {
            $originalBytes = Get-Content -AsByteStream -Path $uuidPath
            Rename-Item -Path $uuidPath -NewName "${uuidPath}.original"
        }

        $PWSH = (Get-Process -Id $PID).MainModule.FileName
        $telemetrySet = Test-Path -Path env:POWERSHELL_TELEMETRY_OPTOUT
        $previousTelemetry = $env:POWERSHELL_TELEMETRY_OPTOUT
    }

    AfterAll {
        if ($uuidFileExists) {
            if (Test-Path -Path "${uuidPath}.original") {
                Rename-Item -NewName $uuidPath -Path "${uuidPath}.original" -Force
            }
            else {
                [System.IO.File]::WriteAllBytes($uuidPath, $originalBytes)
            }
        }

        if ($telemetrySet) {
            $env:POWERSHELL_TELEMETRY_OPTOUT = $previousTelemetry
        }
        elseif (Test-Path -Path env:POWERSHELL_TELEMETRY_OPTOUT) {
            Remove-Item env:POWERSHELL_TELEMETRY_OPTOUT
        }
    }

    AfterEach {
        if (Test-Path -Path $uuidPath) {
            Remove-Item -Path $uuidPath
        }
        if (Test-Path -Path env:POWERSHELL_TELEMETRY_OPTOUT) {
            Remove-Item env:POWERSHELL_TELEMETRY_OPTOUT
        }
    }

    It "Should keep CanSendTelemetry false regardless of POWERSHELL_TELEMETRY_OPTOUT" {
        foreach ($value in @($null, "no", "0", "false", "yes", "1", "true")) {
            if ($null -eq $value) {
                if (Test-Path -Path env:POWERSHELL_TELEMETRY_OPTOUT) {
                    Remove-Item env:POWERSHELL_TELEMETRY_OPTOUT
                }
            }
            else {
                $env:POWERSHELL_TELEMETRY_OPTOUT = $value
            }

            $result = & $PWSH -NoProfile -Command '[Microsoft.PowerShell.Telemetry.ApplicationInsightsTelemetry]::CanSendTelemetry'
            $result | Should -Be "False"
        }
    }

    It "Should never create a telemetry.uuid file on startup" {
        if (Test-Path env:POWERSHELL_TELEMETRY_OPTOUT) {
            Remove-Item -Path env:POWERSHELL_TELEMETRY_OPTOUT
        }

        & $PWSH -NoProfile -Command "exit"
        $uuidPath | Should -Not -Exist
    }

    It "Should not load the Application Insights assembly" {
        $loaded = & $PWSH -NoProfile -Command @'
            $null = [Microsoft.PowerShell.Telemetry.ApplicationInsightsTelemetry]::CanSendTelemetry
            [AppDomain]::CurrentDomain.GetAssemblies() |
                Where-Object { $_.GetName().Name -like '*ApplicationInsights*' } |
                ForEach-Object { $_.GetName().Name }
'@
        $loaded | Should -BeNullOrEmpty
        Join-Path -Path $PSHOME -ChildPath 'Microsoft.ApplicationInsights.dll' | Should -Not -Exist
    }

    It "Should not expose telemetry send methods on the compatibility stub" {
        $methods = [Microsoft.PowerShell.Telemetry.ApplicationInsightsTelemetry].GetMethods() |
            Where-Object { $_.DeclaringType -eq [Microsoft.PowerShell.Telemetry.ApplicationInsightsTelemetry] } |
            ForEach-Object Name

        $methods | Should -Not -Contain 'SendPSCoreStartupTelemetry'
        $methods | Should -Not -Contain 'SendTelemetryMetric'
        $methods | Should -Not -Contain 'SendModuleTelemetryMetric'
        $methods | Should -Not -Contain 'SendUseTelemetry'
        $methods | Should -Not -Contain 'SendExperimentalUseData'
    }

    It "Should not perform a background update check on startup" {
        $output = & $PWSH -NoProfile -Command 'exit' 2>&1 | Out-String
        $output | Should -Not -Match 'A new PowerShell stable release is available'
        $output | Should -Not -Match 'https://aka.ms/powershell-release'
    }

    It "Should not expose the legacy TelemetryAPI type used by PowerShellGet" {
        ('Microsoft.PowerShell.Telemetry.Internal.TelemetryAPI' -as [type]) | Should -BeNullOrEmpty
    }
}
