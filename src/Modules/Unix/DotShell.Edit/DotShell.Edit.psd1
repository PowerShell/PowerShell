@{
    RootModule = 'DotShell.Edit.dll'
    ModuleVersion = '1.0.0'
    GUID = '9a4c1e70-2d5b-4f18-8c33-6b7e0a91d2f4'
    Author = 'Dot Shell'
    CompanyName = 'Dot Shell'
    Description = 'Bundled Neovim editor, formatter, and search cmdlets for Dot Shell'
    PowerShellVersion = '7.0'
    CompatiblePSEditions = @('Core')
    CmdletsToExport = @(
        'Edit-DotFile',
        'Format-DotFile',
        'Find-DotFile',
        'Search-DotText'
    )
    AliasesToExport = @('edit', 'ed', 'ff', 'fg')
    FunctionsToExport = @()
}
