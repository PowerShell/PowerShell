# Copyright (c) Microsoft Corporation.
# Licensed under the MIT License.

Describe 'Store release notes' {
    BeforeAll {
        $script:generator = Join-Path $PSScriptRoot '..\..\.pipelines\store\Get-StoreReleaseNotes.ps1'
        $script:changelogPath = Join-Path $TestDrive 'changelog.md'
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
