@{
    RootModule = 'DotShell.Archive.dll'
    ModuleVersion = '1.0.0'
    GUID = 'b4e8c1a0-6d27-4f91-9c3a-7e5b2d1840f6'
    Author = 'Dot Shell'
    CompanyName = 'Dot Shell'
    Description = 'Built-in web, media, livestream, and optical disc archiver for Dot Shell'
    PowerShellVersion = '7.0'
    CompatiblePSEditions = @('Core')
    CmdletsToExport = @(
        'Save-DotWebArchive',
        'Get-DotWebArchive',
        'Search-DotWebArchive',
        'Export-DotWebArchive',
        'Test-DotWebArchive',
        'Get-DotWaybackSnapshot',
        'Submit-DotWaybackUrl',
        'Save-DotMediaArchive',
        'Get-DotMediaArchive',
        'Test-DotMediaArchive',
        'Get-DotDiscDrive',
        'Get-DotDiscTitle',
        'Save-DotDiscArchive'
    )
    AliasesToExport = @(
        'warc',
        'archive-site',
        'ls-warc',
        'archive-media',
        'archive-video',
        'archive-audio',
        'archive-gallery',
        'archive-stream',
        'ls-disc',
        'rip-disc',
        'rip-dvd',
        'rip-bluray',
        'rip-cd'
    )
    FunctionsToExport = @()
}
