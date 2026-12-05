# Copyright (c) Microsoft Corporation.
# Licensed under the MIT License.

Describe 'Get-Help -IncludeUnknown' -Tags 'CI' {
    BeforeAll {
        $scriptWithUnknown = Join-Path $TestDrive 'WithUnknown.ps1'
        Set-Content -Path $scriptWithUnknown -Value @'
<#
.SYNOPSIS
Short synopsis.

.RISK CLASSIFICATION
Low

.ENVIRONMENT ASSUMPTIONS
Runs on PowerShell 7
with network access.

Second paragraph.

.VERSION
1.2.3
#>
param()
'@

        $scriptOnlyUnknown = Join-Path $TestDrive 'OnlyUnknown.ps1'
        Set-Content -Path $scriptOnlyUnknown -Value @'
<#
.REQUIREMENTS
- PowerShell 7
#>
param()
'@

        $scriptTwoBlocks = Join-Path $TestDrive 'TwoBlocks.ps1'
        Set-Content -Path $scriptTwoBlocks -Value @'
<#
.SYNOPSIS
First block synopsis.

.FIRST SECTION
Shown.
#>

<#
.SECOND SECTION
Not shown.
#>
param()
'@

        $scriptStandardOnly = Join-Path $TestDrive 'StandardOnly.ps1'
        Set-Content -Path $scriptStandardOnly -Value @'
<#
.SYNOPSIS
Standard synopsis.

.DESCRIPTION
Standard description.
#>
param()
'@

        $scriptNoHelp = Join-Path $TestDrive 'NoHelp.ps1'
        Set-Content -Path $scriptNoHelp -Value 'param()'

        function Test-IncludeUnknownFunction {
            <#
            .SYNOPSIS
            Function synopsis.

            .REQUIREMENTS
            - PowerShell 7
            #>
            param()
        }
    }

    Context 'Without -IncludeUnknown' {
        It 'does not add unknown sections' {
            $help = Get-Help $scriptWithUnknown
            $help.PSObject.Properties['UnknownSections'] | Should -BeNullOrEmpty
            ($help | Out-String -Width 200) | Should -Not -Match 'RISK CLASSIFICATION'
        }

        It 'does not add unknown sections with -Full' {
            $help = Get-Help $scriptWithUnknown -Full
            $help.PSObject.Properties['UnknownSections'] | Should -BeNullOrEmpty
            ($help | Out-String -Width 200) | Should -Not -Match 'RISK CLASSIFICATION'
        }

        It 'does not change the output of a script that has only standard sections' {
            $help = Get-Help $scriptStandardOnly -Full
            $help.Synopsis | Should -BeExactly 'Standard synopsis.'
            $help.PSObject.Properties['UnknownSections'] | Should -BeNullOrEmpty
        }
    }

    Context 'With -IncludeUnknown' {
        It 'collects the unknown sections in file order with headings exactly as written' {
            $help = Get-Help $scriptWithUnknown -IncludeUnknown
            $help.UnknownSections.Heading | Should -Be @('.RISK CLASSIFICATION', '.ENVIRONMENT ASSUMPTIONS', '.VERSION')
        }

        It 'collects the text of a section' {
            $help = Get-Help $scriptWithUnknown -IncludeUnknown
            $help.UnknownSections[0].Text | Should -BeExactly 'Low'
            $help.UnknownSections[2].Text | Should -BeExactly '1.2.3'
        }

        It 'preserves internal blank lines' {
            $help = Get-Help $scriptWithUnknown -IncludeUnknown
            $help.UnknownSections[1].Text | Should -BeExactly "Runs on PowerShell 7`nwith network access.`n`nSecond paragraph."
        }

        It 'shows only the unknown sections when used alone' {
            $text = Get-Help $scriptWithUnknown -IncludeUnknown | Out-String -Width 200
            $text | Should -Match '\.RISK CLASSIFICATION'
            $text | Should -Match '\.ENVIRONMENT ASSUMPTIONS'
            $text | Should -Match '\.VERSION'
            $text | Should -Not -Match 'Short synopsis'
            $text | Should -Not -Match 'SYNTAX'
        }

        It 'indents the content beneath the heading' {
            $text = Get-Help $scriptWithUnknown -IncludeUnknown | Out-String -Width 200
            $text | Should -Match '\.RISK CLASSIFICATION'
            $text | Should -Match '(?m)^ {4}Low\s*$'
        }

        It 'shows the unknown sections after the standard sections with -Full' {
            $text = Get-Help $scriptWithUnknown -Full -IncludeUnknown | Out-String -Width 200
            $standard = $text.IndexOf('Short synopsis.')
            $standard | Should -BeGreaterThan -1
            $risk = $text.IndexOf('.RISK CLASSIFICATION')
            $risk | Should -BeGreaterThan $standard
            $text.IndexOf('.ENVIRONMENT ASSUMPTIONS') | Should -BeGreaterThan $risk
            $text.IndexOf('.VERSION') | Should -BeGreaterThan $text.IndexOf('.ENVIRONMENT ASSUMPTIONS')
        }

        It 'shows a section when it is the only keyword in the comment block' {
            $help = Get-Help $scriptOnlyUnknown -IncludeUnknown
            $help.UnknownSections.Heading | Should -BeExactly '.REQUIREMENTS'
            $help.UnknownSections.Text | Should -BeExactly '- PowerShell 7'
            (Get-Help $scriptOnlyUnknown -IncludeUnknown | Out-String -Width 200) | Should -Match '\.REQUIREMENTS'
        }

        It 'reads only the first comment-based help block' {
            $help = Get-Help $scriptTwoBlocks -IncludeUnknown
            $help.UnknownSections.Heading | Should -BeExactly '.FIRST SECTION'
            (Get-Help $scriptTwoBlocks -IncludeUnknown | Out-String -Width 200) | Should -Not -Match 'SECOND SECTION'
        }

        It 'works for a function with comment-based help' {
            $help = Get-Help Test-IncludeUnknownFunction -IncludeUnknown
            $help.UnknownSections.Heading | Should -BeExactly '.REQUIREMENTS'
            $help.UnknownSections.Text | Should -BeExactly '- PowerShell 7'
        }

        It 'adds nothing when the comment block has no unknown sections' {
            Get-Help $scriptStandardOnly -IncludeUnknown | Should -BeNullOrEmpty
            $full = Get-Help $scriptStandardOnly -Full -IncludeUnknown
            $full.Synopsis | Should -BeExactly 'Standard synopsis.'
            @($full.UnknownSections).Count | Should -Be 0
        }

        It 'adds nothing when the script has no comment-based help' {
            Get-Help $scriptNoHelp -IncludeUnknown | Should -BeNullOrEmpty
        }

        It 'does not carry over to a later Get-Help without the switch' {
            $null = Get-Help $scriptWithUnknown -IncludeUnknown
            $help = Get-Help $scriptWithUnknown
            $help.PSObject.Properties['UnknownSections'] | Should -BeNullOrEmpty
        }

        It 'cannot be combined with -Detailed' {
            { Get-Help $scriptWithUnknown -IncludeUnknown -Detailed -ErrorAction Stop } | Should -Throw -ErrorId 'AmbiguousParameterSet,Microsoft.PowerShell.Commands.GetHelpCommand'
        }
    }
}
