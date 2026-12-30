Describe 'MyDotPackage' {
    It 'greets the caller' {
        Import-Module "$PSScriptRoot/../MyDotPackage.dsd" -Force
        Get-MyDotPackage -Name 'NixOS' | Should -Match 'NixOS'
    }
}
