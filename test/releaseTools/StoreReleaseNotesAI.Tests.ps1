# Copyright (c) Microsoft Corporation.
# Licensed under the MIT License.

Describe 'Store AI pipeline release changelog input' {
    BeforeAll {
        Import-Module powershell-yaml
        $templatePath = Join-Path $PSScriptRoot '..\..\.pipelines\templates\store-release-notes-ai.yml'
        $script:generationScript = (Get-Content -LiteralPath $templatePath -Raw | ConvertFrom-Yaml).steps[0].inputs.inlineScript
    }

    BeforeEach {
        $script:fixtureRoot = Join-Path $TestDrive ([guid]::NewGuid().ToString())
        foreach ($directory in @('tools\buildCommon', '.pipelines\store', 'changelog', 'output')) {
            $null = New-Item -ItemType Directory -Path (Join-Path $fixtureRoot $directory) -Force
        }
        'function Start-NativeExecution { "test-token-not-a-credential" }' |
            Set-Content -LiteralPath (Join-Path $fixtureRoot 'tools\buildCommon\startNativeExecution.ps1')
        @'
param($Endpoint, $DeploymentName, $AccessToken, $OutputDirectory, $DiagnosticDirectory, $ChangelogPath, $ReleaseTag)
[ordered]@{ ChangelogPath = $ChangelogPath; ReleaseTag = $ReleaseTag } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $OutputDirectory 'received.json')
'@ | Set-Content -LiteralPath (Join-Path $fixtureRoot '.pipelines\store\Test-StoreReleaseNotesAI.ps1')
        '# Listing preparation fixture' |
            Set-Content -LiteralPath (Join-Path $fixtureRoot '.pipelines\store\Set-StoreReleaseNotes.ps1')
        $script:previousEnvironment = @{}
        foreach ($name in @('AI_CHANGELOG_DIRECTORY', 'AI_CHANGELOG_COMMIT', 'AI_CHANGELOG_PATH', 'AI_RELEASE_TAG')) {
            $previousEnvironment[$name] = [Environment]::GetEnvironmentVariable($name)
        }
        $env:AI_CHANGELOG_DIRECTORY = Join-Path $fixtureRoot 'changelog'
        $env:AI_CHANGELOG_COMMIT = 'not-a-fixture-commit'
        $env:AI_CHANGELOG_PATH = 'not-a-fixture-path'
        $env:AI_RELEASE_TAG = 'v7.7.1'
        $script:inputScript = $generationScript.
            Replace('${{ parameters.RepositoryRoot }}', $fixtureRoot).
            Replace('${{ parameters.OutputDirectory }}', (Join-Path $fixtureRoot 'output')).
            Replace('${{ parameters.DiagnosticDirectory }}', (Join-Path $fixtureRoot 'diagnostics'))
        Mock Invoke-WebRequest { throw 'Release input must not fetch a remote fixture.' }
    }

    AfterEach {
        foreach ($name in $previousEnvironment.Keys) {
            [Environment]::SetEnvironmentVariable($name, $previousEnvironment[$name])
        }
    }

    It 'uses the current release artifact and tag rather than the pinned test changelog' {
        $path = Join-Path $env:AI_CHANGELOG_DIRECTORY '7.7.md'
        '## [7.7.1]' | Set-Content -LiteralPath $path
        & ([scriptblock]::Create($inputScript))
        $received = Get-Content -LiteralPath (Join-Path $fixtureRoot 'output\received.json') -Raw | ConvertFrom-Json
        $received.ChangelogPath | Should -BeExactly $path
        $received.ReleaseTag | Should -BeExactly 'v7.7.1'
        Join-Path $fixtureRoot 'output\Set-StoreReleaseNotes.ps1' | Should -Exist
        Should -Invoke Invoke-WebRequest -Times 0 -Exactly
    }

    It 'rejects <Count> changelog files without falling back to the pinned test source' -TestCases @(
        @{ Count = 0 }
        @{ Count = 2 }
    ) {
        param($Count)
        for ($index = 0; $index -lt $Count; $index++) {
            '## [7.7.1]' | Set-Content -LiteralPath (Join-Path $env:AI_CHANGELOG_DIRECTORY "$index.md")
        }
        { & ([scriptblock]::Create($inputScript)) } | Should -Throw '*Expected exactly one release changelog*'
        Should -Invoke Invoke-WebRequest -Times 0 -Exactly
    }
}

Describe 'Store release notes AI smoke test' {
    BeforeAll {
        $script:smokeTest = Join-Path $PSScriptRoot '..\..\.pipelines\store\Test-StoreReleaseNotesAI.ps1'
        $script:token = [System.Net.NetworkCredential]::new('test', 'test-token-not-a-credential').SecurePassword
    }

    AfterAll {
        $token.Dispose()
    }

    BeforeEach {
        $script:outputDirectory = Join-Path $TestDrive ([guid]::NewGuid().ToString())
        $script:pdpRoot = Join-Path $TestDrive ([guid]::NewGuid().ToString())
        foreach ($locale in @('en-US', 'fr', 'zh-Hant')) {
            $directory = New-Item -ItemType Directory -Path (Join-Path $pdpRoot $locale)
            '<ProductDescription language="en-us" />' |
                Set-Content -LiteralPath (Join-Path $directory.FullName 'PDP.xml')
        }
        $null = New-Item -ItemType Directory -Path (Join-Path $pdpRoot 'de')
        $script:callParameter = @{
            Endpoint = 'https://powershell-release-ai.openai.azure.com/openai/v1'
            DeploymentName = 'test-deployment'
            AccessToken = $token
            OutputDirectory = $outputDirectory
            PdpRoot = $pdpRoot
        }
        $script:mockResponse = @{
            choices = @(
                @{
                    finish_reason = 'stop'
                    message = @{
                        refusal = $null
                        content = '{"items":[{"id":"entry-1","text":"Fix Clear-Host in remote Windows sessions from non-Windows platforms (Thanks @jborean93!)"},{"id":"entry-2","text":"Require -FetchExternalReference when resolving external Test-Json schema references"}]}'
                    }
                }
            )
        }
        $script:translationResponse = @{
            fr = @{
                choices = @(@{
                    finish_reason = 'stop'
                    message = @{
                        content = '{"locale":"fr","versionLabel":"Version","items":[{"id":"entry-1","text":"Corriger Clear-Host dans les sessions Windows distantes depuis une plateforme non Windows"},{"id":"entry-2","text":"Exiger -FetchExternalReference pour les sch\u00e9mas Test-Json externes"}],"security":"Les derniers correctifs de s\u00e9curit\u00e9","footer":"Consultez le journal complet des modifications :"}'
                    }
                })
            }
            'zh-Hant' = @{
                choices = @(@{
                    finish_reason = 'stop'
                    message = @{
                        content = '{"locale":"zh-Hant","versionLabel":"\u7248\u672c","items":[{"id":"entry-1","text":"\u4fee\u6b63Clear-Host\u554f\u984c"},{"id":"entry-2","text":"Test-Json\u9700\u8981-FetchExternalReference"}],"security":"\u6700\u65b0\u5b89\u5168\u6027\u4fee\u6b63","footer":"\u8acb\u53c3\u95b1\u5b8c\u6574\u8b8a\u66f4\u8a18\u9304\uff1a"}'
                    }
                })
            }
        }
        $capturedResponse = $script:mockResponse
        $capturedTranslation = $script:translationResponse
        Mock Invoke-RestMethod -MockWith ({
            param($Body)
            $payload = [System.Text.Encoding]::UTF8.GetString($Body) | ConvertFrom-Json
            if ($payload.response_format.json_schema.name -like 'store_release_notes_rewrite*') {
                $capturedResponse
            } else {
                $translationInput = $payload.messages[1].content | ConvertFrom-Json
                $capturedTranslation[$translationInput.locale]
            }
        }.GetNewClosure())
    }

    It 'uses the deployment, Entra token and strict schema and saves a reviewable comparison without credentials' {
        & $smokeTest @callParameter

        Should -Invoke Invoke-RestMethod -Times 3 -Exactly -ParameterFilter {
            $payload = [System.Text.Encoding]::UTF8.GetString($Body) | ConvertFrom-Json
            $Uri -eq 'https://powershell-release-ai.openai.azure.com/openai/v1/chat/completions' -and
            $Authentication -eq 'Bearer' -and $Token -eq $script:token -and $MaximumRedirection -eq 0 -and
            $payload.model -ceq 'test-deployment' -and $payload.response_format.type -eq 'json_schema' -and
            $payload.response_format.json_schema.strict -eq $true -and $payload.messages.Count -eq 2
        }
        $result = Get-Content -LiteralPath (Join-Path $outputDirectory 'rewritten.json') -Raw | ConvertFrom-Json
        $result.items.Count | Should -Be 2
        $result.items[0].text | Should -BeExactly 'Fix Clear-Host in remote Windows sessions from non-Windows platforms (Thanks @jborean93!)'
        $comparison = Get-Content -LiteralPath (Join-Path $outputDirectory 'comparison.txt') -Raw
        $comparison | Should -Match 'Human review'
        $comparison | Should -Match 'Original:.*\(#22884\)'
        $comparison | Should -Match 'Rewritten: Fix Clear-Host'
        Get-ChildItem -LiteralPath $outputDirectory -File -Recurse | Get-Content -Raw |
            Should -Not -Match 'test-token-not-a-credential'
    }

    It 'uses PDP directory languages, preserves English and writes complete bounded UTF-8 notes for every listing' {
        & $smokeTest @callParameter

        $translations = Get-Content -LiteralPath (Join-Path $outputDirectory 'translations.json') -Raw | ConvertFrom-Json
        ($translations.locale -join ',') | Should -BeExactly 'en-US,fr,zh-Hant'
        $source = Get-Content -LiteralPath (Join-Path $outputDirectory 'rewritten.json') -Raw | ConvertFrom-Json
        $english = $translations | Where-Object locale -EQ 'en-US'
        $english.releaseNotes | Should -BeLike "*- $($source.items[0].text)*"
        $english.releaseNotes | Should -BeLike '*- The latest security fixes*'
        $french = $translations | Where-Object locale -EQ 'fr'
        $french.releaseNotes | Should -Match 'Corriger Clear-Host'
        $french.releaseNotes | Should -Not -Match 'The latest security fixes'
        $traditional = $translations | Where-Object locale -EQ 'zh-Hant'
        $traditional.releaseNotes | Should -Match ([regex]::Escape(([string][char]0x4fee) + [char]0x6b63 + 'Clear-Host' + [char]0x554f))
        foreach ($translation in $translations) {
            $translation.characterCount | Should -BeLessOrEqual 1500
            $translation.releaseNotes.Length | Should -Be $translation.characterCount
            $translation.releaseNotes | Should -Match 'v7\.7\.1'
            $translation.releaseNotes | Should -Match '\(Thanks @jborean93!\)'
            $translation.releaseNotes | Should -BeLike '*https://github.com/PowerShell/PowerShell/blob/master/CHANGELOG/7.7.md#771'
            $fileText = Get-Content -LiteralPath (Join-Path $outputDirectory "translations\$($translation.locale).txt") -Raw -Encoding utf8
            $fileText | Should -BeExactly $translation.releaseNotes
        }
        $request = Get-Content -LiteralPath (Join-Path $outputDirectory 'translation-requests\zh-Hant.json') -Raw | ConvertFrom-Json
        $payload = $request.messages[1].content | ConvertFrom-Json
        $payload.locale | Should -BeExactly 'zh-Hant'
        $payload.languageName | Should -Match 'Traditional'
        $payload.source.locale | Should -BeExactly 'en-US'
        $payload.protectedIdentifiers | Should -Contain 'Test-Json'
        $payload.protectedIdentifiers | Should -Contain '-FetchExternalReference'
        $payload.source.items[0].text | Should -BeExactly ($source.items[0].text -replace ' \(Thanks @jborean93!\)', '')
        $payload.source.items[0].text | Should -Not -Match '@jborean93'
        $comparison = Get-Content -LiteralPath (Join-Path $outputDirectory 'comparison.txt') -Raw
        $comparison | Should -Match 'Language: fr'
        $comparison | Should -Match 'Language: zh-Hant'
    }

    It 'fails before inference if PDP discovery has no English source' {
        Remove-Item -LiteralPath (Join-Path $pdpRoot 'en-US\PDP.xml')
        { & $smokeTest @callParameter } | Should -Throw '*en-US source language*'
        Should -Invoke Invoke-RestMethod -Times 0
    }

    It 'curates a complete requested release before rewriting and records its source and correct changelog link' {
        $callParameter.ChangelogPath = Join-Path $TestDrive 'release.md'
        $callParameter.ReleaseTag = 'v7.7.0-rc.1'
        @'
## [7.7.0-rc.1]
### Engine Updates and Fixes
- Require `-FetchExternalReference` to resolve external `Test-Json` schema references (#28205)
### General Cmdlet Updates and Fixes
- Fix `Clear-Host` for remote Windows session from a non-Windows platform (#28116) (Thanks @jborean93!)
### Tests
- Excluded test-only change (#9) (Thanks @test-author!)
### Build and Packaging Improvements
- Excluded packaging change (#10)
### Code Cleanup
- Excluded cleanup change (#11)
## [7.7.0-preview.5]
### General Cmdlet Updates and Fixes
- Excluded older release (#12)
'@ | Set-Content -LiteralPath $callParameter.ChangelogPath
        & $smokeTest @callParameter

        $request = Get-Content -LiteralPath (Join-Path $outputDirectory 'request.json') -Raw | ConvertFrom-Json
        $inputEntries = ($request.messages[1].content | ConvertFrom-Json).items
        $inputEntries.Count | Should -Be 2
        $inputEntries[0].text | Should -Match 'Clear-Host.*Thanks @jborean93'
        $inputEntries[1].text | Should -Match 'FetchExternalReference'
        $request.messages[1].content | Should -Not -Match 'Excluded'
        $translations = Get-Content -LiteralPath (Join-Path $outputDirectory 'translations.json') -Raw | ConvertFrom-Json
        foreach ($translation in $translations) {
            $translation.releaseNotes | Should -Match 'v7\.7\.0-rc\.1'
            $translation.releaseNotes | Should -BeLike '*CHANGELOG/preview.md#770-rc1'
            ($translation.includedIds -join ',') | Should -BeExactly 'entry-1,entry-2'
            $translation.omittedIds.Count | Should -Be 0
        }
        $source = Get-Content -LiteralPath (Join-Path $outputDirectory 'source.json') -Raw | ConvertFrom-Json
        $source.eligibleEntryCount | Should -Be 2
        $source.changelogSha256 | Should -BeExactly (Get-FileHash -LiteralPath $callParameter.ChangelogPath -Algorithm SHA256).Hash
        Get-Content -LiteralPath (Join-Path $outputDirectory 'source-changelog.md') -Raw |
            Should -BeExactly (Get-Content -LiteralPath $callParameter.ChangelogPath -Raw)
    }

    It 'fails before inference when a release has no eligible sections' {
        $callParameter.ChangelogPath = Join-Path $TestDrive 'empty-release.md'
        "## [7.7.1]`n### Tests`n- Excluded test" | Set-Content -LiteralPath $callParameter.ChangelogPath
        { & $smokeTest @callParameter } | Should -Throw '*no eligible changelog entries*'
        Should -Invoke Invoke-RestMethod -Times 0
    }

    It 'rejects incomplete or filtered completions: <Reason>' -TestCases @(
        @{ Reason = 'length' }
        @{ Reason = 'content_filter' }
    ) {
        param($Reason)
        $mockResponse.choices[0].finish_reason = $Reason
        { & $smokeTest @callParameter } | Should -Throw '*complete response*'
        $outputDirectory | Should -Not -Exist
    }

    It 'rejects model refusal even when the response otherwise looks valid' {
        $mockResponse.choices[0].message.refusal = 'Cannot comply'
        { & $smokeTest @callParameter } | Should -Throw '*refused*'
        $outputDirectory | Should -Not -Exist
    }

    It 'rejects a response without completion choices' {
        $mockResponse.Remove('choices')
        { & $smokeTest @callParameter } | Should -Throw '*complete response*'
        $outputDirectory | Should -Not -Exist
    }

    It 'rejects an invalid response: <Case>' -TestCases @(
        @{ Case = 'malformed JSON'; Content = 'not JSON'; ExpectedError = '*JSON*' }
        @{ Case = 'missing entries'; Content = '{"items":[]}'; ExpectedError = '*number of entries*' }
        @{ Case = 'extra fields'; Content = '{"items":[],"extra":"unexpected"}'; ExpectedError = '*JSON*' }
        @{ Case = 'wrong text type'; Content = '{"items":[{"id":"entry-1","text":123}]}'; ExpectedError = '*JSON*' }
        @{ Case = 'changed order'; Content = '{"items":[{"id":"entry-2","text":"first"},{"id":"entry-1","text":"second"}]}'; ExpectedError = '*identifiers or ordering*' }
        @{ Case = 'duplicate ids'; Content = '{"items":[{"id":"entry-1","text":"Clear-Host (Thanks @jborean93!)"},{"id":"entry-1","text":"-FetchExternalReference Test-Json"}]}'; ExpectedError = '*identifiers or ordering*' }
    ) {
        param($Content, $ExpectedError)
        $mockResponse.choices[0].message.content = $Content
        { & $smokeTest @callParameter } | Should -Throw $ExpectedError
        $outputDirectory | Should -Not -Exist
    }

    It 'rejects invalid rewritten text: <Case>' -TestCases @(
        @{ Case = 'empty'; Text = ''; ExpectedError = '*unsupported formatting*' }
        @{ Case = 'backticks'; Text = 'Fix `Clear-Host` (Thanks @jborean93!)'; ExpectedError = '*unsupported formatting*' }
        @{ Case = 'PR number'; Text = 'Fix Clear-Host (#22884) (Thanks @jborean93!)'; ExpectedError = '*unsupported formatting*' }
        @{ Case = 'multiple lines'; Text = "Fix Clear-Host`n(Thanks @jborean93!)"; ExpectedError = '*unsupported formatting*' }
        @{ Case = 'bullet prefix'; Text = '- Fix Clear-Host (Thanks @jborean93!)'; ExpectedError = '*unsupported formatting*' }
        @{ Case = 'Markdown link'; Text = 'Fix [Clear-Host](https://example.com) (Thanks @jborean93!)'; ExpectedError = '*unsupported formatting*' }
        @{ Case = 'removed attribution'; Text = 'Fix Clear-Host'; ExpectedError = '*contributor attribution*' }
        @{ Case = 'invented contributor'; Text = 'Fix Clear-Host with @another (Thanks @jborean93!)'; ExpectedError = '*contributor attribution*' }
        @{ Case = 'changed technical name'; Text = 'Fix the console (Thanks @jborean93!)'; ExpectedError = '*technical identifier*' }
        @{ Case = 'technical name suffix'; Text = 'Fix Clear-Hostile (Thanks @jborean93!)'; ExpectedError = '*technical identifier*' }
    ) {
        param($Text, $ExpectedError)
        $content = $mockResponse.choices[0].message.content | ConvertFrom-Json
        $content.items[0].text = $Text
        $mockResponse.choices[0].message.content = $content | ConvertTo-Json -Depth 5
        { & $smokeTest @callParameter } | Should -Throw $ExpectedError
        $outputDirectory | Should -Not -Exist
    }

    It 'propagates authentication and network failures without publishing output' {
        Mock Invoke-RestMethod { throw '403 Forbidden' }
        { & $smokeTest @callParameter } | Should -Throw '*403 Forbidden*'
        $outputDirectory | Should -Not -Exist
    }

    It 'corrects a missing translated identifier and validates the correction before saving it' {
        $rejected = $translationResponse.fr.choices[0].message.content | ConvertFrom-Json
        $rejected.items[1].text = 'Exiger -FetchExternalReference pour les schemas externes'
        $badResponse = @{
            choices = @(@{ finish_reason = 'stop'; message = @{ content = ($rejected | ConvertTo-Json -Depth 5) } })
        }
        $validRewrite = $mockResponse
        $validTranslations = $translationResponse
        Mock Invoke-RestMethod -MockWith ({
            param($Body)
            $payload = [System.Text.Encoding]::UTF8.GetString($Body) | ConvertFrom-Json
            $data = $payload.messages[1].content | ConvertFrom-Json
            if ($payload.response_format.json_schema.name -eq 'store_release_notes_rewrite') {
                $validRewrite
            } elseif ($payload.response_format.json_schema.name -eq 'store_release_notes_fr') {
                $badResponse
            } else {
                $validTranslations[$data.locale]
            }
        }.GetNewClosure())

        & $smokeTest @callParameter -WarningAction SilentlyContinue
        Should -Invoke Invoke-RestMethod -Times 1 -Exactly -ParameterFilter {
            $payload = [System.Text.Encoding]::UTF8.GetString($Body) | ConvertFrom-Json
            $data = $payload.messages[1].content | ConvertFrom-Json
            $payload.response_format.json_schema.name -eq 'store_release_notes_fr_correction' -and
            $data.validationError -like "*technical identifier 'Test-Json'*" -and
            $data.rejectedOutput.items[1].text -notmatch 'Test-Json' -and
            $data.protectedIdentifiers -contains 'Test-Json' -and
            $data.source.items[1].text -match 'Test-Json'
        }
        Should -Invoke Invoke-RestMethod -Times 4 -Exactly
        Get-Content -LiteralPath (Join-Path $outputDirectory 'translations\fr.txt') -Raw |
            Should -Match 'Test-Json'
        $audit = @(Get-Content -LiteralPath (Join-Path $outputDirectory 'corrections.json') -Raw | ConvertFrom-Json)
        $audit.Count | Should -Be 1
        $audit[0].status | Should -BeExactly 'corrected-and-validated'
    }

    It 'corrects rewrite attribution without changing the source or calling unrelated corrections' {
        $validRewrite = $mockResponse
        $rejected = $mockResponse.choices[0].message.content | ConvertFrom-Json
        $rejected.items[0].text = 'Fix Clear-Host in remote Windows sessions from non-Windows platforms'
        $badResponse = @{
            choices = @(@{ finish_reason = 'stop'; message = @{ content = ($rejected | ConvertTo-Json -Depth 5) } })
        }
        $validTranslations = $translationResponse
        Mock Invoke-RestMethod -MockWith ({
            param($Body)
            $payload = [System.Text.Encoding]::UTF8.GetString($Body) | ConvertFrom-Json
            if ($payload.response_format.json_schema.name -eq 'store_release_notes_rewrite') {
                $badResponse
            } elseif ($payload.response_format.json_schema.name -eq 'store_release_notes_rewrite_correction') {
                $validRewrite
            } else {
                $data = $payload.messages[1].content | ConvertFrom-Json
                $validTranslations[$data.locale]
            }
        }.GetNewClosure())

        & $smokeTest @callParameter -WarningAction SilentlyContinue
        Should -Invoke Invoke-RestMethod -Times 4 -Exactly
        Get-Content -LiteralPath (Join-Path $outputDirectory 'translations\en-US.txt') -Raw |
            Should -Match '\(Thanks @jborean93!\)'
    }

    It 'stops after one unsuccessful correction without accepting invalid output' {
        $content = $translationResponse.fr.choices[0].message.content | ConvertFrom-Json
        $content.items[1].text = 'Exiger -FetchExternalReference pour les schemas externes'
        $translationResponse.fr.choices[0].message.content = $content | ConvertTo-Json -Depth 5
        { & $smokeTest @callParameter -WarningAction SilentlyContinue } | Should -Throw "*technical identifier 'Test-Json'*"
        Should -Invoke Invoke-RestMethod -Times 3 -Exactly
        $outputDirectory | Should -Not -Exist
    }

    It 'rejects a changed parameter prefix rather than treating it as prose' {
        $content = $mockResponse.choices[0].message.content | ConvertFrom-Json
        $content.items[1].text = 'Require --FetchExternalReference for external Test-Json schema references'
        $mockResponse.choices[0].message.content = $content | ConvertTo-Json -Depth 5
        { & $smokeTest @callParameter } | Should -Throw "*technical identifier '-FetchExternalReference'*"
        $outputDirectory | Should -Not -Exist
    }

    It 'accepts unchanged technical names in German hyphenated compound nouns' {
        '<ProductDescription language="en-us" />' | Set-Content -LiteralPath (Join-Path $pdpRoot 'de\PDP.xml')
        $content = $translationResponse.fr.choices[0].message.content | ConvertFrom-Json
        $content.locale = 'de'
        $content.items[0].text = 'Clear-Host fuer eine Remotesitzung unter Windows von einer Nicht-Windows-Plattform aus korrigieren'
        $content.items[1].text = '-FetchExternalReference erforderlich machen, um externe Test-Json-Schemareferenzen aufzuloesen'
        $content.security = 'Die neuesten Sicherheitskorrekturen'
        $content.footer = 'Weitere Details finden Sie im vollstaendigen Aenderungsprotokoll:'
        $translationResponse.de = @{
            choices = @(@{ finish_reason = 'stop'; message = @{ content = ($content | ConvertTo-Json -Depth 5) } })
        }
        & $smokeTest @callParameter
        $notes = Get-Content -LiteralPath (Join-Path $outputDirectory 'translations\de.txt') -Raw
        $notes | Should -Match 'Test-Json-Schemareferenzen'
        $notes | Should -Match '\(Thanks @jborean93!\)'
    }

    It 'rejects invalid translated fields: <Field>' -TestCases @(
        @{ Field = 'locale'; Text = 'de'; ExpectedError = '*JSON*' }
        @{ Field = 'security'; Text = ''; ExpectedError = '*unsupported formatting*' }
        @{ Field = 'versionLabel'; Text = "Version`nExtra"; ExpectedError = '*unsupported formatting*' }
        @{ Field = 'footer'; Text = 'See https://example.com'; ExpectedError = '*unsupported formatting*' }
    ) {
        param($Field, $Text, $ExpectedError)
        $content = $translationResponse.fr.choices[0].message.content | ConvertFrom-Json
        $content.$Field = $Text
        $translationResponse.fr.choices[0].message.content = $content | ConvertTo-Json -Depth 5
        { & $smokeTest @callParameter } | Should -Throw $ExpectedError
        $outputDirectory | Should -Not -Exist
    }

    It 'validates translated entries rather than accepting changed attribution or technical names: <Case>' -TestCases @(
        @{ Case = 'attribution'; Text = 'Corriger Clear-Host (Merci @jborean93!)'; ExpectedError = '*contributor attribution*' }
        @{ Case = 'technical name'; Text = 'Corriger Clear-Hostile (Thanks @jborean93!)'; ExpectedError = '*technical identifier*' }
    ) {
        param($Text, $ExpectedError)
        $content = $translationResponse.fr.choices[0].message.content | ConvertFrom-Json
        $content.items[0].text = $Text
        $translationResponse.fr.choices[0].message.content = $content | ConvertTo-Json -Depth 5
        { & $smokeTest @callParameter } | Should -Throw $ExpectedError
        $outputDirectory | Should -Not -Exist
    }

    It 'keeps a translation at exactly 1500 characters without adding a file newline' {
        $content = $translationResponse.fr.choices[0].message.content | ConvertFrom-Json
        $baseline = "$($content.versionLabel): v7.7.1`n`n- $($content.items[0].text) (Thanks @jborean93!)`n- $($content.items[1].text)" +
            "`n- $($content.security)`n`n$($content.footer)`nhttps://github.com/PowerShell/PowerShell/blob/master/CHANGELOG/7.7.md#771"
        $content.items[0].text += 'x' * (1500 - $baseline.Length)
        $translationResponse.fr.choices[0].message.content = $content | ConvertTo-Json -Depth 5
        & $smokeTest @callParameter
        $notes = Get-Content -LiteralPath (Join-Path $outputDirectory 'translations\fr.txt') -Raw -Encoding utf8
        $notes.Length | Should -Be 1500
        $notes | Should -BeLike '*CHANGELOG/7.7.md#771'
    }

    It 'omits whole lower-priority bullets when translation expands to 1501 characters' {
        $content = $translationResponse.fr.choices[0].message.content | ConvertFrom-Json
        $baseline = "$($content.versionLabel): v7.7.1`n`n- $($content.items[0].text) (Thanks @jborean93!)`n- $($content.items[1].text)" +
            "`n- $($content.security)`n`n$($content.footer)`nhttps://github.com/PowerShell/PowerShell/blob/master/CHANGELOG/7.7.md#771"
        $content.items[0].text += 'x' * (1501 - $baseline.Length)
        $translationResponse.fr.choices[0].message.content = $content | ConvertTo-Json -Depth 5
        & $smokeTest @callParameter -WarningVariable omissions -WarningAction SilentlyContinue
        $translations = Get-Content -LiteralPath (Join-Path $outputDirectory 'translations.json') -Raw | ConvertFrom-Json
        $french = $translations | Where-Object locale -EQ 'fr'
        ($french.includedIds -join ',') | Should -BeExactly 'entry-1'
        ($french.omittedIds -join ',') | Should -BeExactly 'entry-2'
        $french.releaseNotes | Should -BeLike "*$($content.items[0].text) (Thanks @jborean93!)*"
        $french.releaseNotes | Should -Not -Match 'FetchExternalReference'
        $french.releaseNotes.Length | Should -BeLessOrEqual 1500
        $french.releaseNotes | Should -BeLike '*CHANGELOG/7.7.md#771'
        $omissions.Count | Should -Be 1
        "$omissions" | Should -BeLike "*entry-2*fr*1,500*"
    }

    It 'skips an individually oversized translation but keeps shorter later bullets and the fixed footer' {
        $content = $translationResponse.fr.choices[0].message.content | ConvertFrom-Json
        $content.items[0].text += 'x' * 1500
        $translationResponse.fr.choices[0].message.content = $content | ConvertTo-Json -Depth 5
        & $smokeTest @callParameter -WarningAction SilentlyContinue
        $translations = Get-Content -LiteralPath (Join-Path $outputDirectory 'translations.json') -Raw | ConvertFrom-Json
        $french = $translations | Where-Object locale -EQ 'fr'
        ($french.includedIds -join ',') | Should -BeExactly 'entry-2'
        ($french.omittedIds -join ',') | Should -BeExactly 'entry-1'
        $french.releaseNotes | Should -Not -Match 'Clear-Host'
        $french.releaseNotes | Should -Match 'FetchExternalReference'
        $french.releaseNotes | Should -BeLike '*CHANGELOG/7.7.md#771'
        $french.characterCount | Should -BeLessOrEqual 1500
    }

    It 'fails without partial output if the required security and footer text cannot fit' {
        $content = $translationResponse.fr.choices[0].message.content | ConvertFrom-Json
        $content.security = 'x' * 1500
        $translationResponse.fr.choices[0].message.content = $content | ConvertTo-Json -Depth 5
        { & $smokeTest @callParameter } | Should -Throw '*1,500-character Store limit*'
        $outputDirectory | Should -Not -Exist
    }

    It 'fails the whole test when a later language is filtered instead of publishing English fallback' {
        $translationResponse['zh-Hant'].choices[0].finish_reason = 'content_filter'
        { & $smokeTest @callParameter } | Should -Throw '*complete response*'
        $outputDirectory | Should -Not -Exist
    }

    It 'saves rejected technical-name responses only as credential-free diagnostics' {
        $callParameter.DiagnosticDirectory = Join-Path $TestDrive ([guid]::NewGuid().ToString())
        $content = $translationResponse.fr.choices[0].message.content | ConvertFrom-Json
        $content.items[1].text = 'Require -FetchExternalReference for Test-Jsonn schemas'
        $translationResponse.fr.choices[0].message.content = $content | ConvertTo-Json -Depth 5
        { & $smokeTest @callParameter } | Should -Throw "*technical identifier 'Test-Json'*"
        $outputDirectory | Should -Not -Exist
        $diagnostic = Get-Content -LiteralPath (Join-Path $callParameter.DiagnosticDirectory 'store_release_notes_fr.response.json') -Raw | ConvertFrom-Json
        $diagnostic.choices[0].message.content | Should -Match 'Test-Jsonn'
        Get-ChildItem -LiteralPath $callParameter.DiagnosticDirectory -File | Get-Content -Raw |
            Should -Not -Match 'test-token-not-a-credential'
    }

    It 'does not send credentials to an unapproved endpoint' {
        $callParameter.Endpoint = 'https://example.com/openai/v1'
        { & $smokeTest @callParameter } | Should -Throw
        Should -Invoke Invoke-RestMethod -Times 0
    }
}

Describe 'Store release notes AI content review' {
    BeforeAll {
        $script:contentTest = Join-Path $PSScriptRoot '..\..\.pipelines\store\Test-StoreReleaseNotesAIContent.ps1'
        $script:generator = Join-Path $PSScriptRoot '..\..\.pipelines\store\Get-StoreReleaseNotes.ps1'
        $script:reviewToken = [System.Net.NetworkCredential]::new('test', 'test-token-not-a-credential').SecurePassword
    }

    AfterAll {
        $reviewToken.Dispose()
    }

    BeforeEach {
        $script:reviewInput = Join-Path $TestDrive ([guid]::NewGuid().ToString())
        $script:reviewOutput = Join-Path $TestDrive ([guid]::NewGuid().ToString())
        $script:reviewDiagnostic = Join-Path $TestDrive ([guid]::NewGuid().ToString())
        $null = New-Item -ItemType Directory -Path (Join-Path $reviewInput 'translations')
        $sourcePath = Join-Path $reviewInput 'source-changelog.md'
        @'
## [7.7.0-rc.1]
### Engine Updates and Fixes
- Require `-FetchExternalReference` to resolve external `Test-Json` schema references (#28205)
### General Cmdlet Updates and Fixes
- Fix `Clear-Host` for remote Windows session from a non-Windows platform (#28116) (Thanks @jborean93!)
### Tests
- Excluded test fix (#99) (Thanks @test-author!)
'@ | Set-Content -LiteralPath $sourcePath
        $source = & $generator -ChangelogPath $sourcePath -ReleaseTag 'v7.7.0-rc.1' -AsObject
        @{
            releaseTag = $source.ReleaseTag
            changelogLink = $source.ChangelogLink
            eligibleEntryCount = $source.Items.Count
            changelogSha256 = (Get-FileHash -LiteralPath $sourcePath -Algorithm SHA256).Hash
        } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $reviewInput 'source.json')
        $english = & $generator -ChangelogPath $sourcePath -ReleaseTag $source.ReleaseTag
        $french = "Version: $($source.ReleaseTag)`n`n- Corriger Clear-Host pour une session Windows distante depuis une plateforme non Windows (Thanks @jborean93!)" +
            "`n- Les derniers correctifs de securite`n`nConsultez le journal complet :`n$($source.ChangelogLink)"
        $listings = @(
            @{ locale = 'en-US'; releaseNotes = $english; characterCount = $english.Length; includedIds = @('entry-1', 'entry-2'); omittedIds = @() }
            @{ locale = 'fr'; releaseNotes = $french; characterCount = $french.Length; includedIds = @('entry-1'); omittedIds = @('entry-2') }
        )
        ConvertTo-Json -InputObject $listings -Depth 5 |
            Set-Content -LiteralPath (Join-Path $reviewInput 'translations.json')
        foreach ($listing in $listings) {
            $listing.releaseNotes | Set-Content -LiteralPath (Join-Path $reviewInput "translations\$($listing.locale).txt") -Encoding utf8 -NoNewline
        }
        $script:reviewParameter = @{
            Endpoint = 'https://powershell-release-ai.openai.azure.com/openai/v1'
            DeploymentName = 'test-deployment'
            AccessToken = $reviewToken
            InputDirectory = $reviewInput
            OutputDirectory = $reviewOutput
            DiagnosticDirectory = $reviewDiagnostic
        }
        $script:reviewResponse = @{
            choices = @(@{
                finish_reason = 'stop'
                message = @{
                    content = '{"reviews":[{"locale":"en-US","passed":true,"issues":[]},{"locale":"fr","passed":true,"issues":[]}]}'
                }
            })
        }
        $capturedReview = $script:reviewResponse
        Mock Invoke-RestMethod -MockWith ({ $capturedReview }.GetNewClosure())
    }

    It 'makes one fresh authenticated call with original entries, final files and intentional omissions, and saves a full review' {
        & $contentTest @reviewParameter
        Should -Invoke Invoke-RestMethod -Times 1 -Exactly -ParameterFilter {
            $payload = [System.Text.Encoding]::UTF8.GetString($Body) | ConvertFrom-Json
            $data = $payload.messages[1].content | ConvertFrom-Json
            $Uri -eq 'https://powershell-release-ai.openai.azure.com/openai/v1/chat/completions' -and
            $Authentication -eq 'Bearer' -and $Token -eq $script:reviewToken -and $MaximumRedirection -eq 0 -and
            $payload.messages.Count -eq 2 -and $payload.response_format.json_schema.strict -eq $true -and
            $payload.response_format.json_schema.name -eq 'store_release_notes_content_review' -and
            $payload.response_format.json_schema.schema.properties.reviews.items.properties.issues.items.properties.itemId.enum -contains 'entry-2' -and
            $data.listings[0].expectedItems.Count -eq 2 -and
            $data.listings[0].expectedItems[1].text -cmatch '^Require `-FetchExternalReference`' -and
            $data.listings[1].expectedItems.Count -eq 1 -and $data.listings[1].expectedItems[0].id -ceq 'entry-1' -and
            ($data.listings.locale -join ',') -ceq 'en-US,fr' -and $data.listings[1].omittedIds[0] -ceq 'entry-2'
        }
        $report = Get-Content -LiteralPath (Join-Path $reviewOutput 'content-review.json') -Raw | ConvertFrom-Json
        $report.status | Should -BeExactly 'passed'
        $report.reviews.Count | Should -Be 2
        $report.notice | Should -Match 'human review'
        Get-ChildItem -LiteralPath $reviewDiagnostic -File | Get-Content -Raw |
            Should -Not -Match 'test-token-not-a-credential'
    }

    It 'saves findings and suggested corrections without failing or rewriting the generated notes' {
        $before = @(Get-ChildItem -LiteralPath $reviewInput -File -Recurse | Get-FileHash | ForEach-Object Hash) -join ','
        $reviewResponse.choices[0].message.content = '{"reviews":[{"locale":"en-US","passed":true,"issues":[]},{"locale":"fr","passed":false,"issues":[{"itemId":"entry-1","explanation":"The translation reverses the remote session platform requirement.","suggestedCorrection":"Restore the original remote Windows session requirement in the French bullet."}]}]}'
        & $contentTest @reviewParameter -WarningVariable reviewWarning -WarningAction SilentlyContinue
        $reviewWarning | Should -Match 'suggested manual corrections'
        $report = Get-Content -LiteralPath (Join-Path $reviewOutput 'content-review.json') -Raw | ConvertFrom-Json
        $report.status | Should -BeExactly 'failed'
        $report.reviews[1].issues[0].itemId | Should -BeExactly 'entry-1'
        $report.reviews[1].issues[0].suggestedCorrection | Should -Match 'Restore the original'
        Get-Content -LiteralPath (Join-Path $reviewOutput 'content-review.txt') -Raw |
            Should -Match 'reverses the remote session platform requirement'
        Get-Content -LiteralPath (Join-Path $reviewOutput 'content-review.txt') -Raw |
            Should -Match 'Suggested correction: Restore the original'
        $after = @(Get-ChildItem -LiteralPath $reviewInput -File -Recurse | Get-FileHash | ForEach-Object Hash) -join ','
        $after | Should -BeExactly $before
    }

    It 'rejects an invalid or incomplete model review: <Case>' -TestCases @(
        @{ Case = 'malformed JSON'; Content = 'not JSON'; ErrorText = '*JSON*' }
        @{ Case = 'empty review'; Content = '{"reviews":[]}'; ErrorText = '*every listing language exactly once*' }
        @{ Case = 'missing language'; Content = '{"reviews":[{"locale":"en-US","passed":true,"issues":[]}]}'; ErrorText = '*every listing language exactly once*' }
        @{ Case = 'duplicate language'; Content = '{"reviews":[{"locale":"en-US","passed":true,"issues":[]},{"locale":"en-US","passed":true,"issues":[]}]}'; ErrorText = '*every listing language exactly once*' }
        @{ Case = 'unknown language'; Content = '{"reviews":[{"locale":"en-US","passed":true,"issues":[]},{"locale":"de","passed":true,"issues":[]}]}'; ErrorText = '*JSON*' }
        @{ Case = 'unsupported issue id'; Content = '{"reviews":[{"locale":"en-US","passed":true,"issues":[]},{"locale":"fr","passed":false,"issues":[{"itemId":"entry-99","explanation":"Changed meaning"}]}]}'; ErrorText = '*JSON*' }
        @{ Case = 'failure without reason'; Content = '{"reviews":[{"locale":"en-US","passed":true,"issues":[]},{"locale":"fr","passed":false,"issues":[]}]}'; ErrorText = '*inconsistent review verdict*' }
        @{ Case = 'pass with issues'; Content = '{"reviews":[{"locale":"en-US","passed":true,"issues":[]},{"locale":"fr","passed":true,"issues":[{"itemId":"entry-1","explanation":"Changed meaning","suggestedCorrection":"Restore original meaning."}]}]}'; ErrorText = '*inconsistent review verdict*' }
        @{ Case = 'blank explanation'; Content = '{"reviews":[{"locale":"en-US","passed":true,"issues":[]},{"locale":"fr","passed":false,"issues":[{"itemId":"entry-1","explanation":"  ","suggestedCorrection":"Restore original meaning."}]}]}'; ErrorText = '*empty review explanation*' }
        @{ Case = 'blank correction'; Content = '{"reviews":[{"locale":"en-US","passed":true,"issues":[]},{"locale":"fr","passed":false,"issues":[{"itemId":"entry-1","explanation":"Changed meaning","suggestedCorrection":"  "}]}]}'; ErrorText = '*empty suggested correction*' }
    ) {
        param($Content, $ErrorText)
        $reviewResponse.choices[0].message.content = $Content
        { & $contentTest @reviewParameter } | Should -Throw $ErrorText
        $reviewOutput | Should -Not -Exist
    }

    It 'rejects a truncated review rather than accepting partial approval' {
        $reviewResponse.choices[0].finish_reason = 'length'
        { & $contentTest @reviewParameter } | Should -Throw '*complete response*'
        $reviewOutput | Should -Not -Exist
    }

    It 'propagates inference failures without publishing an approval' {
        Mock Invoke-RestMethod { throw '403 Forbidden' }
        { & $contentTest @reviewParameter } | Should -Throw '*403 Forbidden*'
        $reviewOutput | Should -Not -Exist
    }

    It 'rejects changed source content before sending it for review' {
        Add-Content -LiteralPath (Join-Path $reviewInput 'source-changelog.md') -Value 'Changed after generation'
        { & $contentTest @reviewParameter } | Should -Throw '*unchanged original changelog*'
        Should -Invoke Invoke-RestMethod -Times 0
    }

    It 'reviews actual files rather than trusting mismatched manifest text' {
        Add-Content -LiteralPath (Join-Path $reviewInput 'translations\fr.txt') -Value 'Changed after generation'
        { & $contentTest @reviewParameter } | Should -Throw '*inconsistent note files*'
        Should -Invoke Invoke-RestMethod -Times 0
    }
}
