Describe 'HelloCsharp' {
    It 'exports Get-HelloCsharp' {
        Import-Module "$PSScriptRoot/../HelloCsharp.dsd" -Force
        Get-Command Get-HelloCsharp | Should -Not -BeNullOrEmpty
    }
}
