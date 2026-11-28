# Copyright (c) Microsoft Corporation.
# Licensed under the MIT License.

Describe "PSSafeConfirmPromptDefault experimental feature" -Tags "CI" {

    BeforeAll {
        $featureName = 'PSSafeConfirmPromptDefault'
        $featureEnabled = [System.Management.Automation.ExperimentalFeature]::IsEnabled($featureName)
    }

    It "is registered as an engine experimental feature" {
        Get-ExperimentalFeature -Name $featureName |
            Should -Not -BeNullOrEmpty
    }

    It "answers the confirm prompt with 'No' by default when feature is enabled" -Skip:(-not $featureEnabled) {
        $script = @"
function Test-It {
    [CmdletBinding(SupportsShouldProcess, ConfirmImpact='High')]
    param()
    if (`$PSCmdlet.ShouldProcess('target','action')) { 'did it' } else { 'skipped' }
}
Test-It -Confirm
"@
        $out = '' | pwsh -NoProfile -Command $script
        $out | Should -Contain 'skipped'
        $out | Should -Not -Contain 'did it'
    }
}
