# Copyright (c) Microsoft Corporation.
# Licensed under the MIT License.

Describe 'Runspace pipe command transport' -Tag 'CI' {
    BeforeAll {
        $powershell = Join-Path $PSHOME 'pwsh'

        function Connect-RunspacePipe {
            $connection = [System.IO.Pipes.NamedPipeClientStream]::new(
                '.', ('ps7_' + $pipeName), [System.IO.Pipes.PipeDirection]::InOut,
                [System.IO.Pipes.PipeOptions]::Asynchronous)
            try {
                $connection.Connect(10000)
                return $connection
            }
            catch {
                $connection.Dispose()
                throw
            }
        }

        function Invoke-PipeCommand {
            param([string]$Command, [switch]$Cancel, [switch]$Disconnect)

            $connection = Connect-RunspacePipe
            $writer = [System.IO.BinaryWriter]::new($connection, [System.Text.Encoding]::UTF8, $true)
            $deadline = [System.Threading.CancellationTokenSource]::new(15000)
            $outputBytes = [System.IO.MemoryStream]::new()
            $errorBytes = [System.IO.MemoryStream]::new()
            try {
                $commandBytes = [System.Text.Encoding]::UTF8.GetBytes($Command)
                $writer.Write([byte][char]'C')
                $writer.Write([int]$commandBytes.Length)
                $writer.Write($commandBytes)
                $writer.Flush()
                $cancelSent = $false
                while ($true) {
                    $header = [byte[]]::new(5)
                    $connection.ReadExactlyAsync([System.Memory[byte]]::new($header), $deadline.Token).AsTask().GetAwaiter().GetResult()
                    $length = [System.BitConverter]::ToInt32($header, 1)
                    if ($length -lt 0 -or $length -gt 16MB) { throw 'Invalid frame length' }
                    $payload = [byte[]]::new($length)
                    $connection.ReadExactlyAsync([System.Memory[byte]]::new($payload), $deadline.Token).AsTask().GetAwaiter().GetResult()
                    switch ([char]$header[0]) {
                        'O' { $outputBytes.Write($payload, 0, $length) }
                        'E' { $errorBytes.Write($payload, 0, $length) }
                        'X' {
                            if ($length -ne 4) { throw 'Invalid completion frame' }
                            return [pscustomobject]@{
                                Output = [System.Text.Encoding]::UTF8.GetString($outputBytes.ToArray())
                                ErrorOutput = [System.Text.Encoding]::UTF8.GetString($errorBytes.ToArray())
                                ExitCode = [System.BitConverter]::ToInt32($payload, 0)
                            }
                        }
                        default { throw 'Unexpected response frame' }
                    }

                    if ($Disconnect -and $outputBytes.Length -gt 0) {
                        return
                    }

                    if ($Cancel -and !$cancelSent -and $outputBytes.Length -gt 0) {
                        $writer.Write([byte][char]'K')
                        $writer.Write([int]0)
                        $writer.Flush()
                        $cancelSent = $true
                    }
                }
            }
            finally {
                $writer.Dispose()
                $connection.Dispose()
                $deadline.Dispose()
                $outputBytes.Dispose()
                $errorBytes.Dispose()
            }
        }
    }

    BeforeEach {
        $pipeName = 'pwsh-test-' + [guid]::NewGuid().ToString('N')
        $startInfo = [System.Diagnostics.ProcessStartInfo]::new($powershell)
        $startInfo.UseShellExecute = $false
        $startInfo.RedirectStandardInput = $true
        $startInfo.RedirectStandardOutput = $true
        $startInfo.RedirectStandardError = $true
        $startInfo.ArgumentList.Add('-rp')
        $startInfo.ArgumentList.Add($pipeName)
        $server = [System.Diagnostics.Process]::Start($startInfo)
        $serverOutput = $server.StandardOutput.ReadToEndAsync()
        $serverError = $server.StandardError.ReadToEndAsync()
        $server.StandardInput.Close()
    }

    AfterEach {
        try {
            if (!$server.HasExited) {
                $null = Invoke-PipeCommand 'exit'
                $server.WaitForExit(10000) | Should -BeTrue
            }
        }
        finally {
            if (!$server.HasExited) { $server.Kill() }
            $server.Dispose()
        }
    }

    It 'retains variables, functions and multiline command state across clients' {
        $first = Invoke-PipeCommand "`$value = 41`nfunction Get-PipeValue { `$value + 1 }`nGet-PipeValue"
        $first.Output.Trim() | Should -BeExactly '42'
        $first.ErrorOutput | Should -BeNullOrEmpty
        $first.ExitCode | Should -Be 0
        $second = Invoke-PipeCommand 'Get-PipeValue'
        $second.Output.Trim() | Should -BeExactly '42'
        $second.ExitCode | Should -Be 0
        $server.HasExited | Should -BeFalse
    }

    It 'reports an occupied pipe name without crashing or disrupting its server' {
        $null = Invoke-PipeCommand '6 * 7'
        $duplicateInfo = [System.Diagnostics.ProcessStartInfo]::new($powershell)
        $duplicateInfo.UseShellExecute = $false
        $duplicateInfo.RedirectStandardOutput = $true
        $duplicateInfo.RedirectStandardError = $true
        $duplicateInfo.ArgumentList.Add('-rp')
        $duplicateInfo.ArgumentList.Add($pipeName)
        $duplicate = [System.Diagnostics.Process]::Start($duplicateInfo)
        $duplicateOutput = $duplicate.StandardOutput.ReadToEndAsync()
        $duplicateError = $duplicate.StandardError.ReadToEndAsync()
        try {
            $duplicate.WaitForExit(10000) | Should -BeTrue
            $duplicate.ExitCode | Should -Be 70
            $duplicateOutput.GetAwaiter().GetResult() | Should -BeNullOrEmpty
            $message = $duplicateError.GetAwaiter().GetResult()
            $message | Should -Match ([regex]::Escape($pipeName))
            $message | Should -Not -Match 'Process terminated|System.Environment.FailFast|at System.IO.Pipes'
            $server.HasExited | Should -BeFalse
            $result = Invoke-PipeCommand '6 * 7'
            $result.Output.Trim() | Should -BeExactly '42'
            $result.ExitCode | Should -Be 0
        }
        finally {
            if (!$duplicate.HasExited) { $duplicate.Kill() }
            $duplicate.Dispose()
        }
    }

    It 'uses the prefixed pipe without conflicting with the unprefixed name' {
        $unprefixed = [System.IO.Pipes.NamedPipeServerStream]::new($pipeName)
        try {
            $result = Invoke-PipeCommand '6 * 7'
            $result.Output.Trim() | Should -BeExactly '42'
            $result.ExitCode | Should -Be 0
        }
        finally {
            $unprefixed.Dispose()
        }
    }

    It 'separates errors from success output and recovers after errors' {
        foreach ($command in @("Write-Error 'pipe-error'; 'success'", "throw 'pipe-error'", 'if (')) {
            $result = Invoke-PipeCommand $command
            $result.ErrorOutput | Should -Not -BeNullOrEmpty
            $result.ExitCode | Should -Not -Be 0
        }
        $result = Invoke-PipeCommand "'recovered'"
        $result.Output.Trim() | Should -BeExactly 'recovered'
        $result.ErrorOutput | Should -BeNullOrEmpty
        $result.ExitCode | Should -Be 0
    }

    It 'captures host output, native streams and failed native exit codes' {
        $result = Invoke-PipeCommand 'Write-Host "host-output"; & "$PSHOME/pwsh" -noprofile -command ''[Console]::Out.WriteLine("native-output"); [Console]::Error.WriteLine("native-error"); exit 3'''
        $result.Output | Should -Match 'host-output'
        $result.Output | Should -Match 'native-output'
        $result.ErrorOutput | Should -Match 'native-error'
        $result.ExitCode | Should -Not -Be 0
    }

    It 'fails prompting commands instead of reading the server console' {
        $result = Invoke-PipeCommand 'Read-Host "input"'
        $result.ExitCode | Should -Not -Be 0
        $result.ErrorOutput | Should -Not -BeNullOrEmpty
    }

    It 'preserves explicit native error redirection and command success state' {
        $result = Invoke-PipeCommand '& "$PSHOME/pwsh" -noprofile -command ''[Console]::Error.WriteLine("merged-error")'' 2>&1'
        $result.Output | Should -Match 'merged-error'
        $result.ErrorOutput | Should -BeNullOrEmpty
        $result.ExitCode | Should -Be 0
        $null = Invoke-PipeCommand '& "$PSHOME/pwsh" -noprofile -command ''exit 3'''
        $result = Invoke-PipeCommand '$?'
        $result.Output.Trim() | Should -BeExactly 'False'
    }

    It 'cancels an active command without losing runspace state' {
        $result = Invoke-PipeCommand '$value = 17; "ready"; Start-Sleep -Seconds 60' -Cancel
        $result.ExitCode | Should -Be 130
        $server.HasExited | Should -BeFalse
        $result = Invoke-PipeCommand '$value'
        $result.Output.Trim() | Should -BeExactly '17'
        $result.ExitCode | Should -Be 0
    }

    It 'continues after a disconnected or malformed client' {
        $connection = Connect-RunspacePipe
        $connection.Dispose()
        $connection = Connect-RunspacePipe
        try {
            $connection.Write([byte[]]@([byte][char]'?', 0, 0, 0, 0), 0, 5)
            $connection.Flush()
        }
        finally {
            $connection.Dispose()
        }
        $result = Invoke-PipeCommand '6 * 7'
        $result.Output.Trim() | Should -BeExactly '42'
        $result.ExitCode | Should -Be 0
    }

    It 'cancels a disconnected client command and accepts another client' {
        Invoke-PipeCommand '$value = 23; "ready"; Start-Sleep -Seconds 60' -Disconnect
        $result = Invoke-PipeCommand '$value'
        $result.Output.Trim() | Should -BeExactly '23'
        $result.ExitCode | Should -Be 0
        $server.HasExited | Should -BeFalse
    }

    It 'only exits on exit and returns the explicit exit code' {
        $result = Invoke-PipeCommand 'exit 7'
        $result.ExitCode | Should -Be 7
        $server.WaitForExit(10000) | Should -BeTrue
        $server.ExitCode | Should -Be 7
        $serverOutput.GetAwaiter().GetResult() | Should -BeNullOrEmpty
        $serverError.GetAwaiter().GetResult() | Should -BeNullOrEmpty
    }
}
