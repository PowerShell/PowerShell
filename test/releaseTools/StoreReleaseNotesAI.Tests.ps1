# Copyright (c) Microsoft Corporation.
# Licensed under the MIT License.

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
        $script:callParameter = @{
            Endpoint = 'https://powershell-release-ai.openai.azure.com/openai/v1'
            DeploymentName = 'test-deployment'
            AccessToken = $token
            OutputDirectory = $outputDirectory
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
        $capturedResponse = $script:mockResponse
        Mock Invoke-RestMethod -MockWith ({ $capturedResponse }.GetNewClosure())
    }

    It 'uses the deployment, Entra token and strict schema and saves a reviewable comparison without credentials' {
        & $smokeTest @callParameter

        Should -Invoke Invoke-RestMethod -Times 1 -Exactly -ParameterFilter {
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
        Get-ChildItem -LiteralPath $outputDirectory | Get-Content -Raw |
            Should -Not -Match 'test-token-not-a-credential'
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

    It 'does not send credentials to an unapproved endpoint' {
        $callParameter.Endpoint = 'https://example.com/openai/v1'
        { & $smokeTest @callParameter } | Should -Throw
        Should -Invoke Invoke-RestMethod -Times 0
    }
}
