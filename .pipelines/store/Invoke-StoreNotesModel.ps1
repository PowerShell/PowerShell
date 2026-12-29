# Copyright (c) Microsoft Corporation.
# Licensed under the MIT License.

function Invoke-StoreNotesModel {
    param(
        [string]$Endpoint,
        [string]$DeploymentName,
        [securestring]$AccessToken,
        [string]$DiagnosticDirectory,
        [string]$Instruction,
        [object]$Content,
        [hashtable]$ResponseSchema,
        [string]$SchemaName
    )

    $request = @{
        model = $DeploymentName
        messages = @(
            @{ role = 'system'; content = $Instruction }
            @{ role = 'user'; content = ($Content | ConvertTo-Json -Depth 10 -Compress) }
        )
        max_completion_tokens = 4096
        response_format = @{
            type = 'json_schema'
            json_schema = @{
                name = $SchemaName
                strict = $true
                schema = $ResponseSchema
            }
        }
    } | ConvertTo-Json -Depth 20

    if (-not [string]::IsNullOrEmpty($DiagnosticDirectory)) {
        $request | Set-Content -LiteralPath (Join-Path $DiagnosticDirectory "$SchemaName.request.json") -Encoding utf8
    }
    $response = Invoke-RestMethod -Uri "$($Endpoint.TrimEnd('/'))/chat/completions" `
        -Method Post -Authentication Bearer -Token $AccessToken -ContentType 'application/json; charset=utf-8' `
        -Body ([System.Text.Encoding]::UTF8.GetBytes($request)) -TimeoutSec 120 -MaximumRedirection 0 -ErrorAction Stop
    if (-not [string]::IsNullOrEmpty($DiagnosticDirectory)) {
        $response | ConvertTo-Json -Depth 12 |
            Set-Content -LiteralPath (Join-Path $DiagnosticDirectory "$SchemaName.response.json") -Encoding utf8
    }

    $choices = @($response.choices)
    if ($choices.Count -ne 1 -or $null -eq $choices[0] -or $choices[0].finish_reason -cne 'stop') {
        throw "Azure OpenAI did not return one complete response for '$SchemaName'. Check for content filtering or a token limit."
    }
    $message = $choices[0].message
    if (-not [string]::IsNullOrEmpty($message.refusal) -or [string]::IsNullOrWhiteSpace($message.content)) {
        throw "Azure OpenAI refused the request or returned no text for '$SchemaName'."
    }
    if (-not (Test-Json -Json $message.content -Schema ($ResponseSchema | ConvertTo-Json -Depth 20) -ErrorAction Stop)) {
        throw "Azure OpenAI returned a response that does not match schema '$SchemaName'."
    }
    [pscustomobject]@{
        Request = $request
        Content = (ConvertFrom-Json -InputObject $message.content)
    }
}
