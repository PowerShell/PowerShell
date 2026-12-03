# Copyright (c) Microsoft Corporation.
# Licensed under the MIT License.

Describe "Update-List Tests" -Tag CI {
    BeforeEach {
        $testObj = [pscustomobject]@{a = [System.Collections.ArrayList]::new(@(1,2,3))}
    }


    It "-Add works" {
        $testObj | Update-List -Property a -Add 4
        $testObj.A | Should -Be 1,2,3,4
    }

    It "-Remove works" {
        Update-List -InputObject $testObj -Property a -Remove 2
        $testObj.A | Should -Be 1,3
    }

    It "-Add with -Remove works" {
        $testObj | Update-List -Property a -Remove 2 -Add 4
        $testObj.A | Should -Be 1,3,4
    }

    It "-Replace works" {
        $testObj | Update-List -Property a -Replace 2,4
        $testObj.A | Should -Be 2,4
    }

    It "Reports an error message when Property is missing" {
        $caughtError = $null

        try {
            $testObj | Update-List -Add 4 -ErrorAction Continue
        }
        catch {
            $caughtError = $_
        }

        ($null -ne $caughtError) | Should -BeTrue
        $caughtError.FullyQualifiedErrorId |
            Should -Be 'MissingPropertyParameter,Microsoft.PowerShell.Commands.UpdateListCommand'
        $caughtError.CategoryInfo.Category |
            Should -Be 'InvalidOperation'
        $caughtError.Exception.Message |
            Should -Not -BeNullOrEmpty
    }

    It "Reports an error message when InputObject is missing" {
        Update-List -Property a -Add 4 `
            -ErrorAction Continue -ErrorVariable updateListErrors

        @($updateListErrors).Count | Should -Be 1
        $updateListErrors[0].FullyQualifiedErrorId |
            Should -Be 'MissingInputObjectParameter,Microsoft.PowerShell.Commands.UpdateListCommand'
        $updateListErrors[0].CategoryInfo.Category |
            Should -Be 'InvalidOperation'
        $updateListErrors[0].Exception.Message |
            Should -Not -BeNullOrEmpty
    }

    It "Reports an error message when a property does not exist" {
        $testObj | Update-List -Property DoesNotExist -Add 4 `
            -ErrorAction Continue -ErrorVariable updateListErrors

        @($updateListErrors).Count | Should -Be 1
        $updateListErrors[0].FullyQualifiedErrorId |
            Should -Be 'MemberDoesntExist,Microsoft.PowerShell.Commands.UpdateListCommand'
        $updateListErrors[0].CategoryInfo.Category |
            Should -Be 'InvalidOperation'
        $updateListErrors[0].Exception.Message |
            Should -Not -BeNullOrEmpty
        $updateListErrors[0].Exception.Message |
            Should -Match 'DoesNotExist'
    }

}
