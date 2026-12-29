# Copyright (c) Microsoft Corporation.
# Licensed under the MIT License.

Describe 'Store release notes' {
    BeforeAll {
        $script:generator = Join-Path $PSScriptRoot '..\..\.pipelines\store\Get-StoreReleaseNotes.ps1'
        $script:changelogPath = Join-Path $TestDrive 'changelog.md'
    }

    Describe 'Preparing Store release-note listings' {
        BeforeAll {
            $script:setNotes = Join-Path $PSScriptRoot '..\..\.pipelines\store\Set-StoreReleaseNotes.ps1'
        }

        BeforeEach {
            $script:listingPath = Join-Path $TestDrive 'StorePackage.json'
            $script:notesPath = Join-Path $TestDrive 'store-release-notes.txt'
            $script:listing = @{
                applicationPackages = @(@{ fileName = 'unchanged.msixbundle' })
                listings = @{
                    'en-us' = @{ baseListing = @{ description = 'PowerShell ___VERSION___'; releaseNotes = '___CHANGELOGLINK___' } }
                    'fr' = @{ baseListing = @{ description = 'PowerShell'; releaseNotes = 'Version ___VERSION___: ___CHANGELOGLINK___' } }
                }
            }
            $listing | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $listingPath
            "Version: v7.7.0`n`n- Fix a cmdlet`n- The latest security fixes" |
                Set-Content -LiteralPath $notesPath -NoNewline
        }

        It 'updates current and older localized placeholders while preserving package metadata' {
            & $setNotes -JsonPath $listingPath -ReleaseNotesPath $notesPath -ReleaseTag v7.7.0
            $result = Get-Content -LiteralPath $listingPath -Raw | ConvertFrom-Json
            $result.listings.'en-us'.baseListing.description | Should -BeExactly 'PowerShell v7.7.0'
            $result.listings.fr.baseListing.description | Should -BeExactly 'PowerShell'
            foreach ($property in $result.listings.PSObject.Properties) {
                $property.Value.baseListing.releaseNotes | Should -BeExactly (Get-Content -LiteralPath $notesPath -Raw)
            }
            $result.applicationPackages[0].fileName | Should -BeExactly 'unchanged.msixbundle'
        }

        It 'does not save partially updated listings when <Placeholder> is missing' -TestCases @(
            @{ Placeholder = 'version'; Description = 'PowerShell'; ReleaseNotes = '___CHANGELOGLINK___' }
            @{ Placeholder = 'changelog'; Description = 'PowerShell ___VERSION___'; ReleaseNotes = 'Missing link placeholder' }
        ) {
            param($Description, $ReleaseNotes)
            $listing.listings.fr.baseListing.description = $Description
            $listing.listings.fr.baseListing.releaseNotes = $ReleaseNotes
            $listing | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $listingPath
            $before = (Get-FileHash -LiteralPath $listingPath).Hash
            { & $setNotes -JsonPath $listingPath -ReleaseNotesPath $notesPath -ReleaseTag v7.7.0 } |
                Should -Throw '*required placeholder*'
            (Get-FileHash -LiteralPath $listingPath).Hash | Should -BeExactly $before
        }

        It 'rejects oversized notes without changing the listing file' {
            ('x' * 1501) | Set-Content -LiteralPath $notesPath -NoNewline
            $before = (Get-FileHash -LiteralPath $listingPath).Hash
            { & $setNotes -JsonPath $listingPath -ReleaseNotesPath $notesPath -ReleaseTag v7.7.0 } |
                Should -Throw '*1,500 characters*'
            (Get-FileHash -LiteralPath $listingPath).Hash | Should -BeExactly $before
        }

        It 'maps generated locale names case-insensitively without substituting English for translations' {
            $directory = Join-Path $TestDrive 'translations'
            $null = New-Item -ItemType Directory -Path $directory -Force
            'English notes' | Set-Content -LiteralPath (Join-Path $directory 'en-US.txt') -NoNewline
            'French notes' | Set-Content -LiteralPath (Join-Path $directory 'fr.txt') -NoNewline
            & $setNotes -JsonPath $listingPath -TranslationDirectory $directory -ReleaseTag v7.7.0
            $result = Get-Content -LiteralPath $listingPath -Raw | ConvertFrom-Json
            $result.listings.'en-us'.baseListing.releaseNotes | Should -BeExactly 'English notes'
            $result.listings.fr.baseListing.releaseNotes | Should -BeExactly 'French notes'
        }

        It 'rejects a missing translation rather than saving a partially updated listing' {
            $directory = Join-Path $TestDrive 'incomplete-translations'
            $null = New-Item -ItemType Directory -Path $directory -Force
            'English notes' | Set-Content -LiteralPath (Join-Path $directory 'en-US.txt') -NoNewline
            $before = (Get-FileHash -LiteralPath $listingPath).Hash
            { & $setNotes -JsonPath $listingPath -TranslationDirectory $directory -ReleaseTag v7.7.0 } |
                Should -Throw "*No generated release-note translation for Store listing 'fr'*"
            (Get-FileHash -LiteralPath $listingPath).Hash | Should -BeExactly $before
        }

        It 'logs the full saved release notes for each locale even when verbose output is not requested' {
            $directory = Join-Path $TestDrive 'logged-translations'
            $null = New-Item -ItemType Directory -Path $directory -Force
            "Version: v7.7.0`n`n- English highlight`n- Security fixes" |
                Set-Content -LiteralPath (Join-Path $directory 'en-US.txt') -NoNewline
            "Version: v7.7.0`n`n- French highlight`n- Security fixes" |
                Set-Content -LiteralPath (Join-Path $directory 'fr.txt') -NoNewline

            $output = @(& $setNotes -JsonPath $listingPath -TranslationDirectory $directory `
                -ReleaseTag v7.7.0 -Verbose:$false 4>&1)
            $saved = Get-Content -LiteralPath $listingPath -Raw | ConvertFrom-Json
            $output.Count | Should -Be 5
            $output[0] | Should -BeOfType ([System.Management.Automation.VerboseRecord])
            $output[0].Message | Should -BeExactly 'Release Notes for the Store:'
            $index = 1
            foreach ($property in $saved.listings.PSObject.Properties) {
                $output[$index].Message | Should -BeExactly "Release notes for '$($property.Name)':"
                $output[$index + 1].Message | Should -BeExactly $property.Value.baseListing.releaseNotes
                $index += 2
            }
        }
    }

    It 'selects the requested release and prioritizes community and general changes without Markdown or PR numbers' {
        @'
# Preview Changelog
## [7.7.0-preview.2]
### General Cmdlet Updates and Fixes
- Newer release (#200)
## [7.7.0-preview.1]
### Engine Updates and Fixes
- Engine fix (#101)
- Community engine fix (#102) (Thanks @engine-contributor!)
### Experimental Features
- Experimental feature (#103)
### Performance
- Performance fix (#104)
### General Cmdlet Updates and Fixes
- Fix `Get-Item` (#105)
- Fix [cmdlet help](https://example.com/help) (#106) (Thanks @cmdlet-contributor!)
- Another general fix (#107)
### Code Cleanup
- Cleanup (#108) (Thanks @cleanup-contributor!)
### Tests
- Test fix (#109)
### Build and Packaging Improvements
- Build fix (#110)
### Documentation and Help Content
- Documentation fix (#111)
## [7.6.0]
### General Cmdlet Updates and Fixes
- Older release (#99)
'@ | Set-Content -LiteralPath $changelogPath

        $notes = & $generator -ChangelogPath $changelogPath -ReleaseTag 'v7.7.0-preview.1'
        $expected = @'
Version: v7.7.0-preview.1

- Fix cmdlet help (Thanks @cmdlet-contributor!)
- Community engine fix (Thanks @engine-contributor!)
- Fix Get-Item
- Another general fix
- Engine fix
- Performance fix
- Experimental feature
- The latest security fixes

Please see the full changelog for additional details:
https://github.com/PowerShell/PowerShell/blob/master/CHANGELOG/preview.md#770-preview1
'@
        $notes | Should -BeExactly $expected.Replace("`r`n", "`n")
    }

    It 'uses the correct changelog URL for <Tag>' -TestCases @(
        @{ Tag = 'v7.7.0-rc.1'; File = 'preview'; Anchor = '770-rc1' }
        @{ Tag = 'v7.7.1'; File = '7.7'; Anchor = '771' }
    ) {
        param($Tag, $File, $Anchor)

        "## [$($Tag.Substring(1))]`n### General Cmdlet Updates and Fixes`n- Fix a cmdlet (#123)" |
            Set-Content -LiteralPath $changelogPath
        $notes = & $generator -ChangelogPath $changelogPath -ReleaseTag $Tag
        $notes | Should -BeLike "*CHANGELOG/$File.md#$Anchor"
        $notes | Should -BeLike "Version: $Tag*"
    }

    It 'keeps whole bullets at the exact limit and logs omissions without losing the footer' {
        '## [7.7.1]' | Set-Content -LiteralPath $changelogPath
        $baseline = & $generator -ChangelogPath $changelogPath -ReleaseTag 'v7.7.1'
        $text = 'x' * (1500 - $baseline.Length - "- `n".Length)
        @"
## [7.7.1]
### General Cmdlet Updates and Fixes
- $text (#123)
- Does not fit (#124)
"@ | Set-Content -LiteralPath $changelogPath

        $notes = & $generator -ChangelogPath $changelogPath -ReleaseTag 'v7.7.1' -WarningVariable omitted -WarningAction SilentlyContinue
        $notes.Length | Should -Be 1500
        $notes | Should -BeLike "*- $text`n- The latest security fixes*"
        $notes | Should -Not -BeLike '*Does not fit*'
        $notes | Should -BeLike '*CHANGELOG/7.7.md#771'
        $omitted.Count | Should -Be 1
        "$omitted" | Should -BeLike '*Does not fit*'
    }

    It 'skips oversized entries but includes shorter entries in the remaining space' {
        $oversized = 'x' * 1500
        @"
## [7.7.1]
### General Cmdlet Updates and Fixes
- $oversized (#123) (Thanks @contributor!)
- Short fix (#124)
"@ | Set-Content -LiteralPath $changelogPath

        $notes = & $generator -ChangelogPath $changelogPath -ReleaseTag 'v7.7.1' -WarningVariable omitted -WarningAction SilentlyContinue
        $notes.Length | Should -BeLessOrEqual 1500
        $notes | Should -BeLike "*- Short fix`n- The latest security fixes*"
        $omitted.Count | Should -Be 1
    }

    It 'preserves changelog order for entries with the same priority' {
        @'
## [7.7.1]
### General Cmdlet Updates and Fixes
- First fix (#123) (Thanks @first!)
- Second fix (#124) (Thanks @second!)
- Third fix (#125) (Thanks @third!)
'@ | Set-Content -LiteralPath $changelogPath

        $notes = & $generator -ChangelogPath $changelogPath -ReleaseTag 'v7.7.1'
        $notes | Should -Match '(?s)First fix.*Second fix.*Third fix'
    }

    It 'returns ordered raw eligible entries before length selection when structured output is requested' {
        $oversized = 'x' * 1500
        @"
## [7.7.0-rc.1]
### Engine Updates and Fixes
- $oversized (#123) (Thanks @engine-contributor!)
### General Cmdlet Updates and Fixes
- Fix ``Get-Item`` (#124)
### Tests
- Excluded test (#125)
"@ | Set-Content -LiteralPath $changelogPath
        $result = & $generator -ChangelogPath $changelogPath -ReleaseTag 'v7.7.0-rc.1' -AsObject
        $result.ReleaseTag | Should -BeExactly 'v7.7.0-rc.1'
        $result.ChangelogLink | Should -BeLike '*CHANGELOG/preview.md#770-rc1'
        $result.Items.Count | Should -Be 2
        $result.Items[0].id | Should -BeExactly 'entry-1'
        $result.Items[0].text | Should -BeExactly "$oversized (#123) (Thanks @engine-contributor!)"
        $result.Items[1].text | Should -BeExactly 'Fix `Get-Item` (#124)'
    }

    It 'fails if the requested release is absent rather than publishing another version' {
        '## [7.7.0]' | Set-Content -LiteralPath $changelogPath
        { & $generator -ChangelogPath $changelogPath -ReleaseTag 'v7.7.1' } |
            Should -Throw "*Release 'v7.7.1' was not found*"
    }
}
