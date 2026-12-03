# Copyright (c) Microsoft Corporation.
# Licensed under the MIT License.

[System.Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSAvoidUsingConvertToSecureStringWithPlainText', '')]
param()

Import-Module HelpersCommon
Import-Module HelpersRemoting

function GetRandomString()
{
    return [System.IO.Path]::GetFileNameWithoutExtension([System.IO.Path]::GetRandomFileName())
}

Describe "New-PSSession basic test" -Tag @("CI") {
    It "New-PSSession should not crash powershell" {
        if ( -not (Get-WsManSupport)) {
            Set-ItResult -Skipped -Because "MI library not available for this platform"
            return
        }

        { New-PSSession -ComputerName (GetRandomString) -Authentication Basic } |
           Should -Throw -ErrorId "InvalidOperation,Microsoft.PowerShell.Commands.NewPSSessionCommand"
    }
}

Describe "Basic Auth over HTTP not allowed on Unix" -Tag @("CI") {
    It "New-PSSession should throw when specifying Basic Auth over HTTP on Unix" -Skip:($IsWindows) {
        if ( -not (Get-WsManSupport)) {
            Set-ItResult -Skipped -Because "MI library not available for this platform"
            return
        }

        $password = ConvertTo-SecureString -String (GetRandomString) -AsPlainText -Force
        $credential = [PSCredential]::new('username', $password)

        $err = ({New-PSSession -ComputerName 'localhost' -Credential $credential -Authentication Basic}  | Should -Throw -PassThru  -ErrorId 'System.Management.Automation.Remoting.PSRemotingDataStructureException,Microsoft.PowerShell.Commands.NewPSSessionCommand')
        $err.Exception | Should -BeOfType System.Management.Automation.Remoting.PSRemotingTransportException
        # Should be PSRemotingErrorId.ConnectFailed
        # Ensures we are looking at the expected instance
        $err.Exception.ErrorCode | Should -Be 801
    }

    # Skip this test for macOS because the latest OS release is incompatible with our shipped libmi for WinRM/OMI.
    It "New-PSSession should NOT throw a ConnectFailed exception when specifying Basic Auth over HTTPS on Unix" -Skip:($IsWindows) {
        if ( -not (Get-WsManSupport)) {
            Set-ItResult -Skipped -Because "MI library not available for this platform"
            return
        }

        $password = ConvertTo-SecureString -String (GetRandomString) -AsPlainText -Force
        $credential = [PSCredential]::new('username', $password)

        # use a Uri that specifies HTTPS to test Basic Auth logic.
        # NOTE: The connection is expected to fail but not with a  ConnectFailed exception
        $uri = "https://localhost"
        New-PSSession -Uri $uri -Credential $credential -Authentication Basic -ErrorVariable err
        $err.Exception | Should -BeOfType System.Management.Automation.Remoting.PSRemotingTransportException
        $err.FullyQualifiedErrorId | Should -Be '1,PSSessionOpenFailed'
        $err.Exception.HResult | Should -Be 0x80131501
    }
}

Describe "JEA session Transcript script test" -Tag @("Feature", 'RequireAdminOnWindows') {
    BeforeAll {

        $skipTest = ! $IsWindows -or !(Test-CanWriteToPsHome)
        if ($skipTest) {
            Push-DefaultParameterValueStack @{ "it:skip" = $true }
            return
        }

        try {
            Enable-PSRemoting -SkipNetworkProfileCheck -ErrorAction Stop
        }
        catch {
            Write-Verbose -Verbose "exception: $_"
            Push-DefaultParameterValueStack @{ "it:skip" = $true }
            $skipTest = $true
            return
        }
    }

    AfterAll {
        if ($skipTest) {
            Pop-DefaultParameterValueStack
        }
    }

    It "Configuration name should be in the transcript header" {
        [string] $RoleCapDirectory = (New-Item -Path "$TestDrive\RoleCapability" -ItemType Directory -Force).FullName
        [string] $PSSessionConfigFile = "$RoleCapDirectory\TestConfig.pssc"
        [string] $transScriptFile = "$RoleCapDirectory\*.txt"
        try
        {
            New-PSSessionConfigurationFile -Path $PSSessionConfigFile -TranscriptDirectory $RoleCapDirectory -SessionType RestrictedRemoteServer
            Register-PSSessionConfiguration -Name JEA -Path $PSSessionConfigFile -Force -ErrorAction SilentlyContinue
            $scriptBlock = {Enter-RemoteSession -ComputerName Localhost -ConfigurationName JEA; Exit-PSSession}
            # Invoke the script block in a different PowerShell instance so that when TestDrive tries to delete $RoleCapDirectory,
            # the transcription has finished and the files are not locked.
            [powershell]::Create().AddScript($scriptBlock).Invoke()
            $headerFile = Get-ChildItem $transScriptFile | Sort-Object LastWriteTime | Select-Object -Last 1
            $header = Get-Content $headerFile | Out-String
            $header | Should -Match "Configuration Name: JEA"
        }
        finally
        {
            Unregister-PSSessionConfiguration -Name JEA -Force -ErrorAction SilentlyContinue
        }
    }
}

Describe "JEA session Get-Help test" -Tag @("CI", 'RequireAdminOnWindows') {
    BeforeAll {

        $skipTest = ! $IsWindows -or !(Test-CanWriteToPsHome)
        if ($skipTest) {
            Push-DefaultParameterValueStack @{ "it:skip" = $true }
            return
        }

        try {
            Enable-PSRemoting -SkipNetworkProfileCheck -ErrorAction Stop
        }
        catch {
            Write-Verbose -Verbose "Enable-PSRemoting failed: $($_.Message)"
            Push-DefaultParameterValueStack @{ "it:skip" = $true }
            $skipTest = $true
            return
        }
    }

    AfterAll {
        if ($skipTest) {
            Pop-DefaultParameterValueStack
            return
        }
    }

    It "Get-Help should work in JEA sessions" {
        [string] $RoleCapDirectory = (New-Item -Path "$TestDrive\RoleCapability" -ItemType Directory -Force).FullName
        [string] $PSSessionConfigFile = "$RoleCapDirectory\TestConfig.pssc"
        try
        {
            New-PSSessionConfigurationFile -Path $PSSessionConfigFile -TranscriptDirectory $RoleCapDirectory -SessionType RestrictedRemoteServer
            Register-PSSessionConfiguration -Name JEA -Path $PSSessionConfigFile -Force -ErrorAction SilentlyContinue
            $scriptBlock = {Enter-RemoteSession -ComputerName Localhost -ConfigurationName JEA; Get-Help Get-Command; Exit-PSSession}
            # Invoke the script block in a different PowerShell instance so that when TestDrive tries to delete $RoleCapDirectory,
            # the transcription has finished and the files are not locked.
            $helpContent = [powershell]::Create().AddScript($scriptBlock).Invoke()
            $helpContent | Should -Not -BeNullOrEmpty
        }
        finally
        {
            Unregister-PSSessionConfiguration -Name JEA -Force -ErrorAction SilentlyContinue
            Remove-Item $RoleCapDirectory -Recurse -Force -ErrorAction SilentlyContinue
        }
    }

    It "Get-Help should throw <ExpectedError> on <command>" -TestCases (Get-HelpNetworkTestCases) {
        param(
            $Command,
            $ExpectedError
        )

        [string] $RoleCapDirectory = (New-Item -Path "$TestDrive\RoleCapability" -ItemType Directory -Force).FullName
        [string] $PSSessionConfigFile = "$RoleCapDirectory\TestConfig.pssc"
        $configurationName = 'RestrictedWithNoGetHelpProxy'
        try
        {
            New-PSSessionConfigurationFile -Path $PSSessionConfigFile `
                -SessionType Empty `
                -LanguageMode NoLanguage `
                -ModulesToImport 'Microsoft.PowerShell.Utility', 'Microsoft.PowerShell.Core' `
                -VisibleCmdlets 'Get-command', 'measure-object', 'select-object', 'enter-pssession', 'get-formatdata', 'out-default', 'out-file', 'exit-pssession', 'get-help'
            Register-PSSessionConfiguration -Name $configurationName -Path $PSSessionConfigFile -Force -ErrorAction SilentlyContinue
            $scriptBlock = [scriptblock]::Create("Get-Help -Name $Command")
            {Invoke-Command -ConfigurationName $configurationName -ComputerName localhost -ScriptBlock $scriptBlock -ErrorAction Stop} |
                Should -Throw -ErrorId $ExpectedError
        }
        finally
        {
            Unregister-PSSessionConfiguration -Name $configurationName -Force -ErrorAction SilentlyContinue
            Remove-Item $RoleCapDirectory -Recurse -Force -ErrorAction SilentlyContinue
        }
    }
}

Describe "Nested pipeline requests are not honored on a language-constrained endpoint" -Tags 'Feature','RequireAdminOnWindows' {
    BeforeAll {
        $skipTest = !$IsWindows -or !(Test-IsElevated) -or !(Test-CanWriteToPsHome)
        if ($skipTest) {
            Push-DefaultParameterValueStack @{ 'It:Skip' = $true }
            return
        }

        # Outside a debugger stop, restricted endpoints must refuse client-driven nesting even
        # when a trusted proxy temporarily raises the live language mode to FullLanguage.
        # FullLanguage endpoints must continue to support nested pipelines.
        function Invoke-BoundedPipeline {
            param(
                [System.Management.Automation.Runspaces.Pipeline] $Pipeline,
                [int] $TimeoutSec = 30
            )

            # Nested pipelines require synchronous Invoke(). Run it on a worker so an unanswered
            # request fails the test instead of blocking the Pester thread indefinitely.
            $worker = [powershell]::Create()
            $null = $worker.AddScript({
                param($Pipeline)
                try {
                    @{ Result = $Pipeline.Invoke(); Error = $null }
                }
                catch {
                    @{ Result = $null; Error = $_ }
                }
            }).AddArgument($Pipeline)
            $async = $worker.BeginInvoke()

            if (!$async.AsyncWaitHandle.WaitOne([timespan]::FromSeconds($TimeoutSec))) {
                # Stop/Dispose can also block on an unanswered remoting request. Leave the worker
                # and its runspace alone on this failure path.
                return @{ TimedOut = $true; Result = $null; Error = $null }
            }

            try {
                $invocation = @($worker.EndInvoke($async))[0]
                return @{ TimedOut = $false; Result = $invocation.Result; Error = $invocation.Error }
            }
            finally {
                $async.AsyncWaitHandle.Dispose()
                $worker.Dispose()
            }
        }

        function Invoke-NestedCommandWhileBusy {
            param(
                [string] $ConfigurationName,
                [string] $NestedCommand,
                [switch] $SkipBusyPipeline,
                [switch] $NestedAsCommand
            )

            $runspace = $busy = $nested = $probe = $null
            $timedOut = $sessionHung = $false
            $terminalStates = 'Completed', 'Failed', 'Stopped'
            try {
                $runspace = New-RemoteRunspace -ConfigurationName $ConfigurationName
                $busyState = 'NotStarted'
                if (!$SkipBusyPipeline) {
                    # NoLanguage endpoints reject script text. Invoke the parameter-restricted
                    # Start-Sleep proxy as a command so the trusted proxy can actually run.
                    $busy = $runspace.CreatePipeline()
                    $busyCommand = [System.Management.Automation.Runspaces.Command]::new('Start-Sleep', $false)
                    $busyCommand.Parameters.Add('Seconds', 10)
                    $busy.Commands.Add($busyCommand)
                    $busy.InvokeAsync()
                    $null = Wait-UntilTrue -sb {
                        $busy.PipelineStateInfo.State -eq 'Running' -or
                            $terminalStates -contains $busy.PipelineStateInfo.State
                    } -TimeoutInMilliseconds 30000 -IntervalInMilliseconds 500
                    $busyState = $busy.PipelineStateInfo.State
                    Start-Sleep -Seconds 2
                }

                if ($NestedAsCommand) {
                    $nested = $runspace.CreateNestedPipeline()
                    $nested.Commands.Add([System.Management.Automation.Runspaces.Command]::new($NestedCommand, $false))
                }
                else {
                    $nested = $runspace.CreateNestedPipeline($NestedCommand, $false)
                }

                $invocation = Invoke-BoundedPipeline -Pipeline $nested
                $timedOut = $invocation.TimedOut
                $sessionUsable = $false
                $sessionError = $null
                if (!$timedOut) {
                    if ($null -ne $busy) {
                        $busy.StopAsync()
                        $sessionHung = !(Wait-UntilTrue -sb {
                            $terminalStates -contains $busy.PipelineStateInfo.State
                        } -TimeoutInMilliseconds 10000 -IntervalInMilliseconds 250)
                    }

                    if (!$sessionHung) {
                        $probe = $runspace.CreatePipeline()
                        $probeCommand = [System.Management.Automation.Runspaces.Command]::new('Get-Command', $false)
                        $probeCommand.Parameters.Add('Name', 'Start-Sleep')
                        $probe.Commands.Add($probeCommand)
                        $probeResult = Invoke-BoundedPipeline -Pipeline $probe
                        $sessionHung = $probeResult.TimedOut
                        $sessionError = $probeResult.Error
                        $sessionUsable = !$sessionHung -and $null -eq $sessionError -and @($probeResult.Result).Count -gt 0
                    }
                }

                return @{
                    Result        = $invocation.Result
                    Error         = $invocation.Error
                    BusyState     = $busyState
                    TimedOut      = $timedOut
                    SessionUsable = $sessionUsable
                    SessionError  = $sessionError
                }
            }
            finally {
                # As with the worker, do not dispose a runspace whose invocation timed out.
                if (!$timedOut -and !$sessionHung) {
                    if ($null -ne $busy) {
                        $busy.StopAsync()
                        $sessionHung = !(Wait-UntilTrue -sb {
                            $terminalStates -contains $busy.PipelineStateInfo.State
                        } -TimeoutInMilliseconds 10000 -IntervalInMilliseconds 250)
                    }

                    if (!$sessionHung) {
                        if ($null -ne $probe) { $probe.Dispose() }
                        if ($null -ne $nested) { $nested.Dispose() }
                        if ($null -ne $busy) { $busy.Dispose() }
                        if ($null -ne $runspace) { $runspace.Dispose() }
                    }
                }
            }
        }

        function Get-NestedInvocationErrorIdentity {
            param($Record)

            if ($null -eq $Record) { return '' }

            # PSRP can flatten the refusal to RemoteException. Include the message to distinguish
            # it from an unrelated NoLanguage parser error.
            $parts = [System.Collections.Generic.List[string]]::new()
            $parts.Add([string]$Record.FullyQualifiedErrorId)
            $exception = $Record.Exception
            while ($null -ne $exception) {
                $parts.Add($exception.GetType().FullName)
                $parts.Add([string]$exception.Message)
                if ($exception.SerializedRemoteException) {
                    $parts.Add($exception.SerializedRemoteException.GetType().FullName)
                    $parts.Add([string]$exception.SerializedRemoteException.Message)
                }

                $exception = $exception.InnerException
            }

            return $parts -join ' '
        }

        $configurationNames = @()
        $configName = 'NestedInvocationNoLanguage-' + [guid]::NewGuid().ToString('N')
        $clConfigName = 'NestedInvocationConstrainedLanguage-' + [guid]::NewGuid().ToString('N')
        $constrained = $constrainedIdle = $constrainedCommand = $null
        $constrainedLanguage = $constrainedStopArgsWithTrailing = $unconstrained = $null
        $setupError = $null

        try {
            Enable-PSRemoting -SkipNetworkProfileCheck -ErrorAction Stop
            $configPath = Join-Path $TestDrive "$configName.pssc"
            New-PSSessionConfigurationFile -Path $configPath `
                -SessionType RestrictedRemoteServer `
                -LanguageMode NoLanguage `
                -VisibleCmdlets 'Get-Command', @{ Name = 'Start-Sleep'; Parameters = @{ Name = 'Seconds' } } `
                -ErrorAction Stop
            $null = Register-PSSessionConfiguration -Name $configName -Path $configPath -Force -ErrorAction Stop
            $configurationNames += $configName

            $clConfigPath = Join-Path $TestDrive "$clConfigName.pssc"
            New-PSSessionConfigurationFile -Path $clConfigPath `
                -SessionType RestrictedRemoteServer `
                -LanguageMode ConstrainedLanguage `
                -VisibleCmdlets 'Get-Command', @{ Name = 'Start-Sleep'; Parameters = @{ Name = 'Seconds' } } `
                -ErrorAction Stop
            $null = Register-PSSessionConfiguration -Name $clConfigName -Path $clConfigPath -Force -ErrorAction Stop
            $configurationNames += $clConfigName

            $constrained = Invoke-NestedCommandWhileBusy -ConfigurationName $configName -NestedCommand '1+1'
            $constrainedIdle = Invoke-NestedCommandWhileBusy -ConfigurationName $configName -NestedCommand '1+1' -SkipBusyPipeline
            $constrainedCommand = Invoke-NestedCommandWhileBusy -ConfigurationName $configName -NestedCommand 'Get-Command' -NestedAsCommand
            $constrainedStopArgsWithTrailing = Invoke-NestedCommandWhileBusy -ConfigurationName $configName -NestedCommand '__Get-PSDebuggerStopArgs; 1+1'
            $constrainedLanguage = Invoke-NestedCommandWhileBusy -ConfigurationName $clConfigName -NestedCommand '1+1'
            $unconstrained = Invoke-NestedCommandWhileBusy -NestedCommand '1+1'
        }
        catch {
            # Report setup/probe failures as a named test rather than losing all assertions.
            $setupError = $_
        }
    }

    AfterAll {
        if ($skipTest) {
            Pop-DefaultParameterValueStack
            return
        }

        foreach ($configurationName in $configurationNames) {
            Unregister-PSSessionConfiguration -Name $configurationName -Force -ErrorAction Continue
        }
    }

    It "registers the test endpoints and runs every probe" {
        $setupError | Should -BeNullOrEmpty
    }

    It "runs the trusted proxy while the nested request is sent" {
        $constrained.BusyState | Should -Be 'Running'
    }

    It "answers the nested request promptly instead of blocking" {
        $constrained.TimedOut | Should -BeFalse
    }

    It "refuses the nested request rather than silently producing nothing" {
        $constrained.Error | Should -Not -BeNullOrEmpty
        Get-NestedInvocationErrorIdentity $constrained.Error | Should -Match 'Creation of nested pipelines is not supported'
    }

    It "does not return the refused expression's result" {
        @($constrained.Result) | Should -Not -Contain 2
    }

    It "leaves the session usable after refusing a request" {
        $constrained.SessionUsable | Should -BeTrue
    }

    It "refuses a nested request on an idle runspace too" {
        # The public API can reject this locally. As in the original scenario, only assert that
        # the request neither blocks nor evaluates the expression, not a particular server error.
        $constrainedIdle.TimedOut | Should -BeFalse
        $constrainedIdle.Error | Should -Not -BeNullOrEmpty
        @($constrainedIdle.Result) | Should -Not -Contain 2
    }

    It "refuses a nested non-script command on a constrained endpoint" {
        $constrainedCommand.TimedOut | Should -BeFalse
        $constrainedCommand.Error | Should -Not -BeNullOrEmpty
        Get-NestedInvocationErrorIdentity $constrainedCommand.Error | Should -Match 'Creation of nested pipelines is not supported'
    }

    It "refuses the nested request on a ConstrainedLanguage endpoint" {
        $constrainedLanguage.TimedOut | Should -BeFalse
        $constrainedLanguage.Error | Should -Not -BeNullOrEmpty
        Get-NestedInvocationErrorIdentity $constrainedLanguage.Error | Should -Match 'Creation of nested pipelines is not supported'
    }

    It "refuses a nested script that only starts with the debugger stop-args command" {
        $constrainedStopArgsWithTrailing.TimedOut | Should -BeFalse
        $constrainedStopArgsWithTrailing.Error | Should -Not -BeNullOrEmpty
        Get-NestedInvocationErrorIdentity $constrainedStopArgsWithTrailing.Error | Should -Match 'Creation of nested pipelines is not supported'
        @($constrainedStopArgsWithTrailing.Result) | Should -Not -Contain 2
    }

    It "still honors nested pipelines on an unconstrained endpoint" {
        $unconstrained.TimedOut | Should -BeFalse
        $unconstrained.Error | Should -BeNullOrEmpty
        @($unconstrained.Result) | Should -Contain 2
    }

    It "leaves an unconstrained session usable afterwards" {
        $unconstrained.SessionUsable | Should -BeTrue
    }
}

Describe "Remoting loopback tests" -Tags @('CI', 'RequireAdminOnWindows') {
    BeforeAll {

        $skipTest = ! $IsWindows
        if ($skipTest) {
            Push-DefaultParameterValueStack @{ "it:skip" = $true }
            return
        }

        try {
            Enable-PSRemoting -SkipNetworkProfileCheck -ErrorAction Stop
        }
        catch {
            Write-Verbose -Verbose "Enable-PSRemoting failed: $($_.Message)"
            Push-DefaultParameterValueStack @{ "it:skip" = $true }
            $skipTest = $true
            return
        }

        $configName = "PowerShell." + $PSVersionTable.GitCommitId
        $configuration = Get-PSSessionConfiguration -Name $configName -ErrorAction Ignore
        if ($null -eq $configuration) {
            Push-DefaultParameterValueStack @{ "it:skip" = $true }
            $skipTest = $true
            return
        }

        $endPoint = $configuration.Name
        $disconnectedSession = New-RemoteSession -ConfigurationName $endPoint -ComputerName localhost | Disconnect-PSSession
        $closedSession = New-RemoteSession -ConfigurationName $endPoint -ComputerName localhost
        $closedSession.Runspace.Close()
        $openSession = New-RemoteSession -ConfigurationName $endPoint

        $ParameterError = @(
            @{
                parameters    = @{
                    'InDisconnectedSession' = $true
                    'AsJob'                 = $true
                    'ScriptBlock'           = {1}
                    'ComputerName'          = 'localhost'
                    'ConfigurationName'     = $endpoint
                }
                expectedError = 'System.InvalidOperationException,Microsoft.PowerShell.Commands.InvokeCommandCommand'
                title         = 'Cannot use InDisconnectedState and AsJob together'
            },
            @{
                parameters    = @{
                    'ScriptBlock' = {1}
                    'SessionName' = 'SomeSessionName'
                }
                expectedError = 'System.InvalidOperationException,Microsoft.PowerShell.Commands.InvokeCommandCommand'
                title         = 'Cannot use SessionName without InDisconnectedSession'
            },
            @{
                parameters    = @{
                    'ScriptBlock' = { 1 }
                    'Session'     = $disconnectedSession
                    'ErrorAction' = 'Stop'
                }
                expectedError = 'InvokeCommandCommandInvalidSessionState,Microsoft.PowerShell.Commands.InvokeCommandCommand'
                title         = 'Cannot use Invoke-Command on a disconnected session'
            }
            @{
                parameters    = @{
                    'ScriptBlock' = { 1 }
                    'Session'     = $closedSession
                    'ErrorAction' = 'Stop'
                }
                expectedError = 'InvokeCommandCommandInvalidSessionState,Microsoft.PowerShell.Commands.InvokeCommandCommand'
                title         = 'Cannot use Invoke-Command on a closed session'
            }
        )

        function script:ValidateSessionInfo($session, $state)
        {
            $session.ComputerName | Should -BeExactly 'localhost'
            $session.ConfigurationName | Should -BeExactly $endPoint
            $session.State | Should -Be $state
        }
    }

    AfterAll {
        If ($skipTest) {
            Pop-DefaultParameterValueStack
            return
        }

        if($IsWindows)
        {
            Remove-PSSession $disconnectedSession,$closedSession,$openSession -ErrorAction SilentlyContinue
        }
    }

    It 'Can connect to default endpoint' {
        $session = New-RemoteSession -ConfigurationName $endPoint

        try {
            ValidateSessionInfo -session $session -state 'Opened'
        }
        finally {
            $session | Remove-PSSession -ErrorAction SilentlyContinue
        }
    }

    It 'Can execute command in a disconnected session' {
        $session = Invoke-RemoteCommand -InDisconnectedSession -ComputerName 'localhost' -ScriptBlock { 1 + 1 } -ConfigurationName $endPoint
        try {
            ValidateSessionInfo -session $session -state 'Disconnected'

            $result = Receive-PSSession -Session $session
            $result | Should -Be 2
            $result.PSComputerName | Should -BeExactly 'localhost'
        }
        finally {
            $session | Remove-PSSession -ErrorAction SilentlyContinue
        }
    }

    It 'Can disconnect and connect to PSSession' {
        $session = New-RemoteSession -ConfigurationName $endPoint
        try {
            ValidateSessionInfo -session $session -state 'Opened'
            Disconnect-PSSession -Session $session

            ValidateSessionInfo -session $session -state 'Disconnected'
            Connect-RemoteSession -Session $session

            $result = Invoke-Command -Session $session -ScriptBlock { 1 + 1 }
            $result | Should -Be 2
            $result.PSComputerName | Should -BeExactly 'localhost'
        }
        finally {
            $session | Remove-PSSession -ErrorAction SilentlyContinue
        }
    }

    It "<title>" -TestCases $ParameterError {
        param($parameters, $expectedError)

        { Invoke-Command @parameters } | Should -Throw -ErrorId $expectedError
    }

    It 'Can execute command if one of the sessions is available' {
        try {
            $result = Invoke-Command -Session $openSession,$disconnectedSession,$closedSession -ScriptBlock { 1+1 } -ErrorAction SilentlyContinue
        }
        catch {
            if($_.FullyQualifiedErrorId -ne 'InvokeCommandCommandInvalidSessionState,Microsoft.PowerShell.Commands.InvokeCommandCommand')
            {
                # We expect the error from $disconnectedSession and $closedSession. Hence, throw otherwise.
                throw $_
            }
        }

        $result.Count | Should -Be 1
        $result | Should -Be 2
    }

    It 'Can execute command without creating new scope' {
        Invoke-Command -NoNewScope -ScriptBlock { $sameScopeVariable = 'SetInCurrentScope' }
        $sameScopeVariable | Should -BeExactly 'SetInCurrentScope'
    }

    It 'Can execute command from a file' {
        $fileName = "$testdrive/remotingscript.ps1"
        '1 + 1' | Out-File $fileName
        $result = Invoke-Command -FilePath $fileName -Session $openSession
        $result | Should -Be 2
    }

    It 'Can invoke-command as job' {
        $result = Invoke-Command -ScriptBlock { 1 + 1 } -Session $openSession -AsJob | Receive-Job -AutoRemoveJob -Wait -ErrorAction SilentlyContinue
        $result | Should -Be 2
    }

    It 'Can connect to all disconnected sessions by name' {
        $connectionNames = @("DiscPSS$(Get-Random)", "DiscPSS$(Get-Random)")
        $connectionNames | ForEach-Object { $null = New-RemoteSession -ComputerName localhost -ConfigurationName $endpoint -Name $_ | Disconnect-PSSession}

        Connect-RemoteSession -ComputerName localhost -Name $connectionNames -ConfigurationName $endpoint
        $sessions = Get-PSSession -Name $connectionNames
        try {
            $sessions | ForEach-Object {
                ValidateSessionInfo -session $_ -state 'Opened'
            }
        }
        finally {
            $sessions | Remove-PSSession -ErrorAction SilentlyContinue
        }
    }

    It 'Can pass values through $using' {
        $number = 100
        $result = Invoke-Command -Session $openSession -ScriptBlock { $using:number }
        $result | Should -Be 100
    }

    It '$Host.Version should be PSVersion' {
        $session = New-RemoteSession -ConfigurationName $endPoint
        try {
            $result = Invoke-Command -Session $session -ScriptBlock { $Host.Version }
            Write-Verbose "host version: $result" -Verbose
            $result | Should -Be $PSVersionTable.PSVersion
        }
        finally {
            $session | Remove-PSSession -ErrorAction Ignore
        }
    }

    It 'Language Mode is FullLanguage by default' {
        $session = New-RemoteSession -ConfigurationName $endPoint
        try {
            $result = Invoke-Command -Session $session -ScriptBlock { $ExecutionContext.SessionState.LanguageMode }
            $result | Should -Be ([System.Management.Automation.PSLanguageMode]::FullLanguage)
        } finally {
            $session | Remove-PSSession -ErrorAction Ignore
        }
    }

    It 'Remote session has up-to-date TPA list' {
        $session = New-RemoteSession -ConfigurationName $endPoint
        try {
            $tpa_remote = Invoke-Command -Session $session -ScriptBlock { [AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES') -split ';' | Sort-Object -Unique }
            $tpa_local = [AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES') -split ';' | Sort-Object -Unique

            # 2 DLLs are intentionally excluded from the WinRM session side.
            $diff = Compare-Object -ReferenceObject $tpa_local -DifferenceObject $tpa_remote
            $diff | Should -HaveCount 2
            $diff | ForEach-Object SideIndicator | Sort-Object -Unique | Should -Be '<='

            $actualDlls = $diff.InputObject | Split-Path -Leaf
            $actualDlls | Should -Contain 'Microsoft.PowerShell.GraphicalHost.dll'
            $actualDlls | Should -Contain 'pwsh.dll'
        } finally {
            $session | Remove-PSSession -ErrorAction Ignore
        }
    }
}
