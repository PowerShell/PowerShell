@{
    RootModule = 'DotShell.Docs.dll'
    ModuleVersion = '1.0.0'
    GUID = '9b4d2e71-6c8a-4f13-a2d0-5e7c1b9f3048'
    Author = 'Dot Shell'
    CompanyName = 'Dot Shell'
    Description = 'Dash/Zeal docset manager, searcher, scraper, and offline documentation viewer for Dot Shell'
    PowerShellVersion = '7.0'
    CompatiblePSEditions = @('Core')
    CmdletsToExport = @(
        'Get-DotDocset',
        'Find-DotDocset',
        'Install-DotDocset',
        'Uninstall-DotDocset',
        'Search-DotDoc',
        'Open-DotDoc',
        'New-DotDocset'
    )
    AliasesToExport = @('doc', 'sdoc', 'odoc', 'mkdocset')
    FunctionsToExport = @()
}
