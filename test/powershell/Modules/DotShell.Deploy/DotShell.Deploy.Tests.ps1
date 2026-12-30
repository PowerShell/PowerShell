# Copyright (c) Dot Shell contributors.
# Licensed under the MIT License.

Describe "DotShell.Deploy module" -Tag CI {
    BeforeAll {
        Import-Module DotShell.Deploy -ErrorAction Stop
    }

    It "is discovered from the built dotsh module path" {
        Get-Module DotShell.Deploy | Should -Not -BeNullOrEmpty
        (Get-Module DotShell.Deploy).Path | Should -Match 'DotShell\.Deploy'
    }

    It "exports fleet, rollback, and provisioning cmdlets" {
        Get-Command Get-DotFleetNode | Should -Not -BeNullOrEmpty
        Get-Command Build-DotFleet | Should -Not -BeNullOrEmpty
        Get-Command Invoke-DotFleetCommand | Should -Not -BeNullOrEmpty
        Get-Command Upload-DotFleetKey | Should -Not -BeNullOrEmpty
        Get-Command Deploy-DotFleet | Should -Not -BeNullOrEmpty
        Get-Command Publish-DotFleet | Should -Not -BeNullOrEmpty
        Get-Command Undo-DotFleetDeployment | Should -Not -BeNullOrEmpty
        Get-Command Install-DotFleetNode | Should -Not -BeNullOrEmpty
    }

    It "supports -WhatIf on destructive deploy and install cmdlets" {
        (Get-Command Deploy-DotFleet).Parameters.ContainsKey('WhatIf') | Should -BeTrue
        (Get-Command Undo-DotFleetDeployment).Parameters.ContainsKey('WhatIf') | Should -BeTrue
        (Get-Command Install-DotFleetNode).Parameters.ContainsKey('WhatIf') | Should -BeTrue
        (Get-Command Install-DotFleetNode).Parameters['Confirm'].SwitchParameter | Should -BeTrue
    }
}
