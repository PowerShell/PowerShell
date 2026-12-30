# Dot Shell interactive defaults. User profiles run afterward.
if (Get-Module PSReadLine) {
    try {
        $stateHome = $env:XDG_STATE_HOME
        if ([string]::IsNullOrEmpty($stateHome)) {
            $stateHome = Join-Path $HOME '.local/state'
        }
        $historyDirectory = Join-Path $stateHome 'dotshell'
        [System.IO.Directory]::CreateDirectory($historyDirectory) | Out-Null
        Set-PSReadLineOption -HistorySavePath (Join-Path $historyDirectory 'history.txt')
        Set-PSReadLineKeyHandler -Key UpArrow -Function HistorySearchBackward
        Set-PSReadLineKeyHandler -Key DownArrow -Function HistorySearchForward
    } catch {
        # A read-only home should not prevent starting the shell.
    }
}

Register-ArgumentCompleter -Native -CommandName nix -ScriptBlock {
    param($wordToComplete, $commandAst, $cursorPosition)
    $commands = @('build', 'develop', 'eval', 'flake', 'path-info', 'profile', 'run', 'search', 'shell', 'store', 'print-dev-env')
    if ($commandAst.CommandElements.Count -gt 2) {
        $commands = switch ($commandAst.CommandElements[1].Extent.Text) {
            'flake' { @('check', 'metadata', 'show', 'update', 'lock') }
            'profile' { @('add', 'list', 'remove', 'upgrade', 'history', 'rollback') }
            'store' { @('gc', 'optimise', 'path-info') }
            default { @() }
        }
    }
    $commands | Where-Object { $_.StartsWith($wordToComplete, [StringComparison]::OrdinalIgnoreCase) } |
        ForEach-Object { [System.Management.Automation.CompletionResult]::new($_, $_, 'ParameterValue', $_) }
}

Register-ArgumentCompleter -Native -CommandName nixos-rebuild -ScriptBlock {
    param($wordToComplete, $commandAst, $cursorPosition)
    @('build', 'dry-build', 'test', 'boot', 'switch') |
        Where-Object { $_.StartsWith($wordToComplete, [StringComparison]::OrdinalIgnoreCase) } |
        ForEach-Object { [System.Management.Automation.CompletionResult]::new($_, $_, 'ParameterValue', $_) }
}
