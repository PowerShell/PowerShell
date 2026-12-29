# Copyright (c) Microsoft Corporation.
# Licensed under the MIT License.

<#
.SYNOPSIS
Sets version placeholders and generated release notes in a local StoreBroker JSON file.
.DESCRIPTION
Prepares listing metadata using English notes or a complete set of localized text
files named for their Store locales. Does not submit or publish anything to the Store.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$JsonPath,

    [Parameter(Mandatory, ParameterSetName = 'English')]
    [string]$ReleaseNotesPath,

    [Parameter(Mandatory, ParameterSetName = 'Localized')]
    [string]$TranslationDirectory,

    [Parameter(Mandatory)]
    [ValidatePattern('^v\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?$')]
    [string]$ReleaseTag
)

$ErrorActionPreference = 'Stop'
$translationFiles = @{}
if ($PSCmdlet.ParameterSetName -eq 'Localized') {
    foreach ($file in Get-ChildItem -LiteralPath $TranslationDirectory -Filter '*.txt' -File) {
        if ($translationFiles.ContainsKey($file.BaseName)) {
            throw "Duplicate translation locale '$($file.BaseName)'."
        }
        $translationFiles[$file.BaseName] = $file.FullName
    }
}
$json = Get-Content -LiteralPath $JsonPath -Raw | ConvertFrom-Json
$listingProperties = @($json.listings.PSObject.Properties)
if ($listingProperties.Count -eq 0) {
    throw "Store listings are missing from '$JsonPath'."
}
foreach ($listingProperty in $listingProperties) {
    $language = $listingProperty.Name
    $notesPath = $ReleaseNotesPath
    if ($PSCmdlet.ParameterSetName -eq 'Localized') {
        if (-not $translationFiles.ContainsKey($language)) {
            throw "No generated release-note translation for Store listing '$language'."
        }
        $notesPath = $translationFiles[$language]
    }
    $storeReleaseNotes = Get-Content -LiteralPath $notesPath -Raw -Encoding utf8
    if ([string]::IsNullOrWhiteSpace($storeReleaseNotes) -or $storeReleaseNotes.Length -gt 1500) {
        throw "Store release notes in '$notesPath' must contain between 1 and 1,500 characters."
    }
    $baseListing = $listingProperty.Value.baseListing
    $description = $baseListing.description
    if ([string]::IsNullOrWhiteSpace($description)) {
        throw "Store description for '$language' is missing from '$JsonPath'."
    }
    $releaseNotes = $baseListing.releaseNotes
    if ([string]::IsNullOrWhiteSpace($releaseNotes)) {
        throw "Store release notes for '$language' are missing from '$JsonPath'."
    }
    # Older localized listings retain the version placeholder in release notes.
    if ($description.Contains('___VERSION___')) {
        $baseListing.description = $description.Replace('___VERSION___', $ReleaseTag)
    } elseif ($releaseNotes.Contains('___VERSION___')) {
        $releaseNotes = $releaseNotes.Replace('___VERSION___', $ReleaseTag)
    } else {
        throw "Store listing for '$language' does not contain the required placeholder '___VERSION___'."
    }
    if (-not $releaseNotes.Contains('___CHANGELOGLINK___')) {
        throw "Store release notes for '$language' do not contain the required placeholder '___CHANGELOGLINK___'."
    }
    $baseListing.releaseNotes = $storeReleaseNotes
}
$json | ConvertTo-Json -Depth 100 | Set-Content -LiteralPath $JsonPath -Encoding utf8
Write-Verbose -Verbose -Message 'Release Notes for the Store:'
foreach ($listingProperty in $listingProperties) {
    Write-Verbose -Verbose -Message "Release notes for '$($listingProperty.Name)':"
    Write-Verbose -Verbose -Message $listingProperty.Value.baseListing.releaseNotes
}
