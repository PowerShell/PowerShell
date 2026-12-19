# Copyright (c) Microsoft Corporation.
# Licensed under the MIT License.

Import-Module HelpersCommon

Describe "Acl cmdlets are available and operate properly" -Tag CI {
    Context "Windows ACL test" {
        BeforeAll {
            $originalDefaultParameterValues = $PSDefaultParameterValues.Clone()
            $PSDefaultParameterValues["It:Skip"] = -not $IsWindows
        }

        It "Get-Acl returns an ACL DirectorySecurity object"  {
            $ACL = Get-Acl $TESTDRIVE
            $ACL | Should -BeOfType System.Security.AccessControl.DirectorySecurity
        }

        It "Get-Acl -LiteralPath HKLM:Software\Classes\*"  {
            $ACL = Get-Acl -LiteralPath HKLM:Software\Classes\*
            $ACL | Should -BeOfType System.Security.AccessControl.RegistrySecurity
        }

        It "Get-Acl -LiteralPath .\Software\Classes\*"  {
            $currentPath = Get-Location
            Set-Location -LiteralPath HKLM:\
            $ACL = Get-Acl -LiteralPath .\Software\Classes\*
            $ACL | Should -BeOfType System.Security.AccessControl.RegistrySecurity
            $currentPath | Set-Location
        }

        It "Get-Acl -LiteralPath ."  {
            $currentPath = Get-Location
            Set-Location -LiteralPath $TESTDRIVE
            $ACL = Get-Acl -LiteralPath .
            $ACL | Should -BeOfType System.Security.AccessControl.DirectorySecurity
            $currentPath | Set-Location
        }

        It "Get-Acl -LiteralPath .."  {
            $currentPath = Get-Location
            Set-Location -LiteralPath $TESTDRIVE
            $ACL = Get-Acl -LiteralPath ..
            $ACL | Should -BeOfType System.Security.AccessControl.DirectorySecurity
            $currentPath | Set-Location
        }

        It "Get-Acl -Path .\Software\Classes\"  {
            $currentPath = Get-Location
            Set-Location -LiteralPath HKLM:\
            $ACL = Get-Acl -Path .\Software\Classes\
            $ACL | Should -BeOfType System.Security.AccessControl.RegistrySecurity
            $currentPath | Set-Location
        }

        It "Get-Acl -Path ."  {
            $currentPath = Get-Location
            Set-Location -LiteralPath $TESTDRIVE
            $ACL = Get-Acl -Path .
            $ACL | Should -BeOfType System.Security.AccessControl.DirectorySecurity
            $currentPath | Set-Location
        }

        It "Get-Acl -Path .."  {
            $currentPath = Get-Location
            Set-Location -LiteralPath $TESTDRIVE
            $ACL = Get-Acl -Path ..
            $ACL | Should -BeOfType System.Security.AccessControl.DirectorySecurity
            $currentPath | Set-Location
        }

        It "Set-Acl can set the ACL of a directory" {
            Setup -d testdir
            $directory = "$TESTDRIVE/testdir"
            $acl = Get-Acl $directory
            $accessRule = [System.Security.AccessControl.FileSystemAccessRule]::New("Everyone","FullControl","ContainerInherit,ObjectInherit","None","Allow")
            $acl.AddAccessRule($accessRule)
            { $acl | Set-Acl $directory } | Should -Not -Throw

            $newacl = Get-Acl $directory
            $newrule = $newacl.Access | Where-Object { $accessrule.FileSystemRights -eq $_.FileSystemRights -and $accessrule.AccessControlType -eq $_.AccessControlType -and $accessrule.IdentityReference -eq $_.IdentityReference }
            $newrule | Should -Not -BeNullOrEmpty
        }

        It "Can edit SD that contains an orphaned SID" {
            $badSid = [System.Security.Principal.SecurityIdentifier]::new("S-1-5-1234-5678")
            $currentUserSid = [System.Security.Principal.WindowsIdentity]::GetCurrent().User

            $testFilePath = "TestDrive:\pwsh-acl-test.txt"
            $testFile = New-Item -Path $testFilePath -ItemType File -Value 'foo' -Force

            # We should be able to set an SD entry to an untranslatable SID
            $fileSecurity = $testFilePath | Get-Acl
            $fileSecurity.SetGroup($badSid)
            Set-Acl -Path $testFile -AclObject $fileSecurity

            # We should be able to get the SD with an untranslatable SID
            $setSD = Get-Acl -Path $testFile
            $setSD.GetGroup([System.Security.Principal.SecurityIdentifier]) | Should -Be $badSid

            # We should be able to set it back to a known SID
            $setSD.SetGroup($currentUserSid)
            Set-Acl -Path $testFile -AclObject $setSD

            $actual = Get-Acl -Path $testFile
            $actualGroup = $actual.GetGroup([System.Security.Principal.SecurityIdentifier])
            $actualGroup | Should -Be $currentUserSid
        }

        It "Set-Acl without SeSecurityPrivilege follows whether a SACL is present" {
            if (Test-IsElevated) {
                Set-ItResult -Skipped -Because "SeSecurityPrivilege is held, so SACL writes succeed"
            }

            $root = Join-Path $TestDrive "sacl-presence"
            New-Item -ItemType Directory -Path $root | Out-Null

            function New-CaseFile {
                param(
                    [string]$Name,
                    [bool]$ProtectDacl
                )

                $path = Join-Path $root $Name
                New-Item -ItemType File -Path $path | Out-Null
                if ($ProtectDacl) {
                    $current = Get-Acl -LiteralPath $path
                    $current.SetAccessRuleProtection($true, $true)
                    Set-Acl -LiteralPath $path -AclObject $current
                }

                return $path
            }

            function Set-CaseSddl {
                param(
                    [string]$Path,
                    [string]$Sddl
                )

                $acl = [System.Security.AccessControl.FileSecurity]::new()
                $acl.SetSecurityDescriptorSddlForm($Sddl)
                Set-Acl -LiteralPath $Path -AclObject $acl -ErrorAction Stop
            }

            $privilegeErrorId = 'System.Security.AccessControl.PrivilegeNotHeldException,Microsoft.PowerShell.Commands.SetAclCommand'

            # No SACL section: the DACL update succeeds even when the file DACL is protected.
            $protectedUnspecified = New-CaseFile 'protected-unspecified' $true
            { Set-CaseSddl $protectedUnspecified 'D:AI(A;;FA;;;WD)' } | Should -Not -Throw
            (Get-Acl -LiteralPath $protectedUnspecified).AreAccessRulesProtected | Should -BeFalse

            # An explicit SACL with no ACEs is still a SACL change.
            $plainEmpty = New-CaseFile 'plain-empty' $false
            { Set-CaseSddl $plainEmpty 'D:AI(A;;FA;;;WD)S:' } | Should -Throw -ErrorId $privilegeErrorId

            $protectedEmpty = New-CaseFile 'protected-empty' $true
            { Set-CaseSddl $protectedEmpty 'D:PAI(A;;FA;;;WD)S:P' } | Should -Throw -ErrorId $privilegeErrorId
            (Get-Acl -LiteralPath $protectedEmpty).AreAccessRulesProtected | Should -BeTrue

            $plainRule = New-CaseFile 'plain-rule' $false
            { Set-CaseSddl $plainRule 'D:AI(A;;FA;;;WD)S:(AU;SA;FA;;;WD)' } | Should -Throw -ErrorId $privilegeErrorId
        }

        AfterAll {
            $global:PSDefaultParameterValues = $originalDefaultParameterValues
        }
    }
}
