# Copyright (c) Microsoft Corporation.
# Licensed under the MIT License.

<#
.SYNOPSIS
Creates plain-text highlights for the Microsoft Store's 1,500-character release notes field.
.DESCRIPTION
Reads only the requested release's Engine, General, Performance, and Experimental sections.
Community contributions (identified by changelog thanks) come first, followed by general
cmdlet changes and then the other eligible sections, preserving changelog order within each
priority. Only whole bullets that fit are included; omitted bullets produce warnings.
The version, security reminder, and full changelog URL are always retained.
The release pipeline uses these English notes for every Store listing language.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$ChangelogPath,

    [Parameter(Mandatory)]
    [ValidatePattern('^v\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?$')]
    [string]$ReleaseTag
)

$ErrorActionPreference = 'Stop'
$releaseVersion = $ReleaseTag.Substring(1)
$sectionPriority = @{
    'General Cmdlet Updates and Fixes' = 0
    'Engine Updates and Fixes' = 1
    'Performance' = 2
    'Experimental Features' = 3
}
$inRelease = $false
$foundRelease = $false
$section = ''
$entries = @(
    foreach ($line in Get-Content -LiteralPath $ChangelogPath) {
        if ($line -match '^## \[(?<version>[^\]]+)\]') {
            if ($inRelease) {
                break
            }

            $inRelease = $Matches.version -eq $releaseVersion
            $foundRelease = $foundRelease -or $inRelease
            continue
        }

        if (-not $inRelease) {
            continue
        }

        if ($line -match '^###\s+(.+?)\s*$') {
            $section = $Matches[1]
            continue
        }

        if ($sectionPriority.ContainsKey($section) -and $line -match '^-\s+(.+)$') {
            $text = $Matches[1] -replace '\s+\(#\d+\)', '' -replace '`', ''
            $text = $text -replace '\[([^\]]+)\]\([^)]+\)', '$1'
            [pscustomobject]@{
                Text = $text
                CommunityPriority = if ($text -match '\(Thanks\s+@') { 0 } else { 1 }
                SectionPriority = $sectionPriority[$section]
            }
        }
    }
)

if (-not $foundRelease) {
    throw "Release '$ReleaseTag' was not found in '$ChangelogPath'."
}

$changelogFile = if ($releaseVersion.Contains('-')) {
    'preview'
} else {
    ($releaseVersion -split '\.')[0..1] -join '.'
}
$anchor = $releaseVersion.Replace('.', '')
$changelogLink = "https://github.com/PowerShell/PowerShell/blob/master/CHANGELOG/$changelogFile.md#$anchor"
$header = "Version: $ReleaseTag`n`n"
$footer = "- The latest security fixes`n`nPlease see the full changelog for additional details:`n$changelogLink"
$highlights = ''

$orderedEntries = $entries | Sort-Object CommunityPriority, SectionPriority -Stable
foreach ($entry in $orderedEntries) {
    $bullet = "- $($entry.Text)`n"
    if (($header.Length + $highlights.Length + $bullet.Length + $footer.Length) -le 1500) {
        $highlights += $bullet
    } else {
        Write-Warning "Omitting Store highlight to stay within 1,500 characters: $($entry.Text)"
    }
}

"$header$highlights$footer"
