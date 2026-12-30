Describe 'HelloDotscript' {
    It 'exports Get-HelloDotscript' {
        Import-Module "$PSScriptRoot/../HelloDotscript.dsd" -Force
        Get-HelloDotscript -Name 'NixOS' | Should -Match 'NixOS'
    }
}
