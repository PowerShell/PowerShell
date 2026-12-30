# Copyright (c) Microsoft Corporation.
# Licensed under the MIT License.

Describe 'Native command streaming' -Tags 'CI' {
    BeforeAll {
        $powershell = Join-Path $PSHOME 'pwsh'
    }

    It 'Preserves formatting, empty lines, and final formatter output for <Name>' -TestCases @(
        @{ Name = 'strings'; Data = @('first', "embedded`nnewline", '', 'last') }
        @{ Name = 'objects'; Data = @([pscustomobject]@{ Value = 1 }, [pscustomobject]@{ Value = 2 }) }
        @{ Name = 'mixed input'; Data = @('first', [pscustomobject]@{ Value = 1 }, 'last') }
    ) {
        param($Name, $Data)

        $formatted = $Data | Out-String -Stream
        $expected = $OutputEncoding.GetBytes(
            ($formatted -join [Environment]::NewLine) + [Environment]::NewLine).
            ForEach{ '{0:X2}' -f [int]$_ }

        $Data | testexe -readbytes | Should -BeExactly $expected
    }

    It 'Preserves custom Out-String begin, process, and end output' {
        function Out-String {
            [CmdletBinding()]
            param(
                [Parameter(ValueFromPipeline)]
                $InputObject,
                [switch]$Stream
            )

            begin { 'begin' }
            process { "[$InputObject]" }
            end { 'end' }
        }

        $expected = $OutputEncoding.GetBytes(
            (@('begin', '[one]', '[two]', 'end') -join [Environment]::NewLine) + [Environment]::NewLine).
            ForEach{ '{0:X2}' -f [int]$_ }

        'one', 'two' | testexe -readbytes | Should -BeExactly $expected
    }

    It 'Uses OutputEncoding when writing formatted input' {
        $OutputEncoding = [Text.Encoding]::Unicode
        $expected = @($OutputEncoding.GetPreamble()) + @($OutputEncoding.GetBytes("hello$([Environment]::NewLine)"))
        $expectedHex = $expected.ForEach{ '{0:X2}' -f [int]$_ }

        'hello' | testexe -readbytes | Should -BeExactly $expectedHex
    }

    It 'Flushes input before requesting the next upstream object' {
        $acknowledgment = Join-Path $TestDrive 'input-received.txt'
        $command = "[IO.File]::WriteAllText('$acknowledgment', [Console]::ReadLine()); [Console]::ReadLine()"

        & {
            'ready'
            Wait-UntilTrue { Test-Path $acknowledgment } -TimeoutInMilliseconds 30000 -IntervalInMilliseconds 100 | Should -BeTrue
            [IO.File]::ReadAllText($acknowledgment) | Should -BeExactly 'ready'
            'done'
        } | & $powershell -NoProfile -Command $command | Should -BeExactly 'done'
    }

    It 'Preserves output order, empty lines, and an unterminated final line' {
        $command = 'for ($i = 0; $i -lt 4096; $i++) { [Console]::WriteLine($i) }; [Console]::WriteLine(); [Console]::Write("last")'
        $actual = @(& $powershell -NoProfile -Command $command)

        $actual.Count | Should -Be 4098
        $actual[0..4095] | Should -BeExactly ([string[]](0..4095))
        $actual[4096] | Should -BeExactly ''
        $actual[4097] | Should -BeExactly 'last'
    }

    It 'Does not mistake a null CLIXML output record for end of output' {
        $actual = @(& $powershell -NoProfile -Command { $null; 'after' })

        $actual.Count | Should -Be 2
        $actual[0] | Should -BeNullOrEmpty
        $actual[1] | Should -BeExactly 'after'
    }

    It 'Delivers sparse output before the native process exits' {
        $acknowledgment = Join-Path $TestDrive 'output-received.txt'
        $command = @"
[Console]::WriteLine('ready')
`$deadline = [DateTime]::UtcNow.AddSeconds(30)
while (-not [IO.File]::Exists('$acknowledgment')) {
    if ([DateTime]::UtcNow -gt `$deadline) { throw 'Output was not delivered before exit' }
    Start-Sleep -Milliseconds 100
}
[Console]::WriteLine('last')
"@

        & $powershell -NoProfile -Command $command | ForEach-Object {
            if ($_ -eq 'ready') {
                [IO.File]::WriteAllText($acknowledgment, 'received')
            }

            $_
        } | Should -BeExactly 'ready', 'last'
    }
}

Describe 'Native pipeline should have proper encoding' -tags 'CI' {
    It '$OutputEncoding should be set to UTF8 without BOM' {
        $OutputEncoding.BodyName | Should -Be "utf-8"
        $OutputEncoding.GetPreamble().Length | Should -Be 0
    }
}

Describe 'native commands with pipeline' -tags 'Feature' {

    BeforeAll {
        $powershell = Join-Path -Path $PSHOME -ChildPath "pwsh"
    }

    It "native | ps | native doesn't block" {
        $iss = [initialsessionstate]::CreateDefault2();
        $rs = [runspacefactory]::CreateRunspace($iss)
        $rs.Open()

        $ps = [powershell]::Create()
        $ps.Runspace = $rs

        $ps.AddScript("& $powershell -noprofile -command '100;
            Start-Sleep -Seconds 100' |
            ForEach-Object { if (`$_ -eq 100) { 'foo'; exit; }}").BeginInvoke()

        # waiting 30 seconds, because powershell startup time could be long on the slow machines,
        # such as CI
        Wait-UntilTrue { $rs.RunspaceAvailability -eq 'Available' } -timeout 30000 -interval 100 | Should -BeTrue

        $ps.Stop()
        $rs.ResetRunspaceState()
    }

    It "native | native | native should work fine" {

        if ($IsWindows) {
            $result = @(ping.exe | findstr.exe count | findstr.exe ping)
            $result[0] | Should -Match "Usage: ping"
        } else {
            $result = @(ps aux | grep pwsh | grep -v grep)
            $result[0] | Should -Match "pwsh"
        }
    }

    It 'native command should be killed when pipeline is disposed' -Skip:($IsWindows) {
        $yes = (Get-Process 'yes' -ErrorAction Ignore).Count
        yes | Select-Object -First 2
        # wait a little to be sure that the process is ended
        Start-Sleep -Milliseconds 500
        (Get-Process 'yes' -ErrorAction Ignore).Count | Should -Be $yes
    }

    It 'native command should still execute if the current working directory no longer exists with command: <command>' -Skip:($IsWindows) -TestCases @(
        @{ command = 'ps' }
        @{ command = 'start-process ps -nonewwindow'}
    ){
        param($command)

        $wd = New-Item testdrive:/tmp -ItemType directory
        $lock = New-Item testdrive:/lock -ItemType file
        $script = @"
            while (`$null -ne (Get-Item "$lock" -ErrorAction Ignore)) {
                Start-Sleep -Seconds 1
            }

            try {
                `$out = $command
            }
            catch {
                `$null = Set-Content -Path "$testdrive/error" -Value (`$_ | Out-String)
            }

            `$null = Set-Content -Path "$testdrive/out" -Value `$out
"@

        $pwsh = Start-Process -FilePath "${PSHOME}/pwsh" -WorkingDirectory $wd -ArgumentList @('-noprofile','-command',$script)

        Remove-Item -Path $wd -Force
        Remove-Item $lock
        $start = Get-Date

        try {
            while ($null -eq (Get-Item "$testdrive/error" -ErrorAction Ignore) -and $null -eq (Get-Item "$testdrive/out" -ErrorAction Ignore)) {
                if (((Get-Date) - $start).TotalSeconds -gt 60) {
                    throw "Timeout"
                }

                Start-Sleep -Seconds 1
            }
        }
        finally {
            $pwsh | Stop-Process -Force -ErrorAction Ignore
        }

        $err = Get-Item -Path "$testdrive/error" -ErrorAction Ignore
        $err | Should -BeNullOrEmpty -Because $err
        $out = Get-Item -Path "$testdrive/out" -ErrorAction Ignore
        $out | Should -Not -BeNullOrEmpty
    }
}

Describe "Native Command Processor" -tags "Feature" {

    # If powershell receives a StopProcessing, it should kill the native process and all child processes
    # this test should pass and no longer Pending when #2561 is fixed
    It "Should kill native process tree" -Pending {

        # make sure no test processes are running
        Get-Process testexe -ErrorAction SilentlyContinue | Stop-Process

        [int] $numToCreate = 2

        $ps = [PowerShell]::Create().AddCommand("testexe")
        $ps.AddArgument("-createchildprocess")
        $ps.AddArgument($numToCreate)
        $async = $ps.BeginInvoke()
        $ps.InvocationStateInfo.State | Should -Be "Running"

        [bool] $childrenCreated = $false
        while (-Not $childrenCreated)
        {
            $childprocesses = Get-Process testexe -ErrorAction SilentlyContinue
            if ($childprocesses.count -eq $numToCreate+1)
            {
                $childrenCreated = $true
            }
        }

        $startTime = Get-Date
        $beginsync = $ps.BeginStop($null, $async)
        # wait no more than 5 secs for the processes to be terminated, otherwise test has failed
        while (((Get-Date) - $startTime).TotalSeconds -lt 5)
        {
            if (($childprocesses.hasexited -eq $true).count -eq $numToCreate+1)
            {
                break
            }
        }
        $childprocesses = Get-Process testexe
        $count = $childprocesses.count
        $childprocesses | Stop-Process
        $count | Should -Be 0
    }

    It "Should not block running Windows executables" -Skip:(!$IsWindows -or !(Get-Command notepad.exe)) {
        if (Test-IsWindowsArm64) {
            Set-ItResult -Pending -Because "Needs investigation"
        }

        function FindNewNotepad
        {
            Get-Process -Name notepad -ErrorAction Ignore | Where-Object { $_.Id -NotIn $dontKill }
        }

        # We need to kill the windows process we start and can't know the process id, so get a list of
        # notepad processes already running and don't kill any of those.
        $dontKill = Get-Process -Name notepad -ErrorAction Ignore | ForEach-Object { $_.Id }

        try
        {
            $ps = [powershell]::Create().AddScript('notepad.exe; "ran notepad"')
            $async = $ps.BeginInvoke()

            # Wait for up to 30 seconds for either the pipeline to finish (should mean the test succeeded) or
            # for a new instance of notepad to have started (which mean we're blocked)
            $counter = 0
            while (!$async.AsyncWaitHandle.WaitOne(10000) -and $counter -lt 3 -and !(FindNewNotepad))
            {
                $counter++
            }

            # Stop the new instance of notepad
            $newNotepad = FindNewNotepad
            $newNotepad | Should -Not -BeNullOrEmpty
            $newNotepad | Stop-Process

            $async.IsCompleted | Should -BeTrue
            $ps.EndInvoke($async) | Should -Be "ran notepad"
        }
        finally
        {
            if (!$async.IsCompleted)
            {
                $ps.Stop()
            }
            $ps.Dispose()
        }
    }

    It "OutputEncoding should be used" -Skip:(!$IsWindows -or !(Get-Command sfc.exe)) {

        $originalOutputEncoding = [Console]::OutputEncoding
        try {
            [Console]::OutputEncoding = [System.Text.Encoding]::Unicode
            sfc | Out-String | Should -Not -Match "`0"
        }
        finally {
            [Console]::OutputEncoding = $originalOutputEncoding
        }
    }

    It '$ErrorActionPreference does not apply to redirected stderr output' {
        pwsh -noprofile -command '$ErrorActionPreference = ''Stop''; testexe -stderr stop 2>$null; ''hello''; $error; $?' | Should -BeExactly 'hello','True'
    }

    It 'Can start an elevated associated process correctly' -Skip:(
        !$IsWindows -or (!(Test-Path (Join-Path -Path $env:windir -ChildPath 'system32' -AdditionalChildPath 'diskmgmt.msc')))
    ) {
        # test bug https://github.com/PowerShell/PowerShell/issues/13744 where console is blocked
        diskmgmt.msc
        Wait-UntilTrue -sb { (Get-Process mmc).Count -gt 0 } -TimeoutInMilliseconds 5000 -IntervalInMilliseconds 1000 | Should -BeTrue
        Get-Process mmc | Stop-Process
    }

    It 'Can redirect stdout and stderr to different files' {
        testexe -stderrandout testing > $TestDrive/stdout.txt 2> $TestDrive/stderr.txt
        Get-Content $TestDrive/stdout.txt | Should -Be testing
        Get-Content $TestDrive/stderr.txt | Should -Be gnitset
    }

    It 'Reports the real start error when <Script> fails to start' -Skip:(!$IsWindows) -TestCases @(
        @{ Script = '$null = & $args[0]' }
        @{ Script = '& $args[0] 2>$null' }
    ) {
        param($Script)

        # Not a valid executable, so 'CreateProcess' fails and the ShellExecute fallback is used.
        $notAnExe = Join-Path $TestDrive 'notAnExe.exe'
        Set-Content -Path $notAnExe -Value 'not an executable'

        $ps = [powershell]::Create()
        try {
            $null = $ps.AddScript($Script).AddArgument($notAnExe).AddCommand('Out-Default').Invoke()
            $ps.Streams.Error.Count | Should -Be 1
            $ps.Streams.Error[0].FullyQualifiedErrorId | Should -BeExactly 'NativeCommandFailed'
            $ps.Streams.Error[0].Exception.InnerException | Should -BeOfType System.ComponentModel.Win32Exception
        }
        finally {
            $ps.Dispose()
        }
    }

    It 'Reports the directory error when the current location is too long to start a process in' -Skip:(!$IsWindows) {
        # 'CreateProcess' rejects a working directory this long with ERROR_DIRECTORY (267).
        # The ShellExecute fallback must not be used: it would run the program in another directory and not wait for it.
        $longDir = $TestDrive
        while ($longDir.Length -lt 260) {
            $longDir = Join-Path $longDir ('a' * 100)
        }
        $null = New-Item -ItemType Directory -Path $longDir -Force

        Push-Location -LiteralPath $longDir
        try {
            $err = { $null = cmd /c echo ok } | Should -Throw -ErrorId 'NativeCommandFailed' -PassThru
            $err.Exception.InnerException | Should -BeOfType System.ComponentModel.Win32Exception
            $err.Exception.InnerException.NativeErrorCode | Should -Be 267
        }
        finally {
            Pop-Location
        }
    }
}

Describe "Open a text file with NativeCommandProcessor" -tags @("Feature", "RequireAdminOnWindows") {
    BeforeAll {
        if ($IsWindows) {
            $TestFile = Join-Path -Path $TestDrive -ChildPath "TextFileTest.foo"
        } else {
            $TestFile = Join-Path -Path $TestDrive -ChildPath "TextFileTest.txt"
        }
        Set-Content -Path $TestFile -Value "Hello" -Force
        $supportedEnvironment = $true

        if ($IsLinux) {
            $appFolder = "$HOME/.local/share/applications"
            $supportedEnvironment = Test-Path $appFolder
            if ($supportedEnvironment) {
                $mimeDefault = xdg-mime query default text/plain
                Remove-Item $HOME/nativeCommandProcessor.Success -Force -ErrorAction SilentlyContinue
                Set-Content -Path "$appFolder/nativeCommandProcessor.desktop" -Force -Value @"
[Desktop Entry]
Version=1.0
Name=nativeCommandProcessor
Comment=Validate_native_command_processor_open_text_file
Exec=/bin/sh -c 'echo %u > ~/nativeCommandProcessor.Success'
Icon=utilities-terminal
Terminal=true
Type=Application
Categories=Application;
"@
                xdg-mime default nativeCommandProcessor.desktop text/plain
            }
        }
        elseif ($IsWindows) {
            $supportedEnvironment = [System.Management.Automation.Platform]::IsWindowsDesktop
            if ($supportedEnvironment) {
                cmd /c assoc .foo=foofile
                cmd /c ftype foofile=cmd /c echo %1^> $TestDrive\foo.txt
                Remove-Item $TestDrive\foo.txt -Force -ErrorAction SilentlyContinue
            }
        }
    }

    AfterAll {
        Remove-Item -Path $TestFile -Force -ErrorAction SilentlyContinue

        if ($IsLinux -and $supportedEnvironment) {
            xdg-mime default $mimeDefault text/plain
            Remove-Item $appFolder/nativeCommandProcessor.desktop -Force -ErrorAction SilentlyContinue
            Remove-Item $HOME/nativeCommandProcessor.Success -Force -ErrorAction SilentlyContinue
        }
        elseif ($IsWindows -and $supportedEnvironment) {
            cmd /c assoc .foo=
            cmd /c ftype foofile=
        }
    }

    It "Should open text file without error" -Skip:(!$supportedEnvironment) {
        if ($IsMacOS) {
            Set-TestInconclusive -Message "AppleScript is not currently reliable on Az Pipelines"
            $expectedTitle = Split-Path $TestFile -Leaf
            open -F -a TextEdit
            $beforeCount = [int]('tell application "TextEdit" to count of windows' | osascript)
            & $TestFile
            $startTime = Get-Date
            $title = [String]::Empty
            while (((Get-Date) - $startTime).TotalSeconds -lt 30 -and ($title -ne $expectedTitle)) {
                Start-Sleep -Milliseconds 100
                $title = 'tell application "TextEdit" to get name of front window' | osascript
            }
            $afterCount = [int]('tell application "TextEdit" to count of windows' | osascript)
            $afterCount | Should -Be ($beforeCount + 1)
            $title | Should -BeExactly $expectedTitle
            "tell application ""TextEdit"" to close window ""$expectedTitle""" | osascript
            'tell application "TextEdit" to quit' | osascript
        }
        elseif ($IsLinux) {
            # Validate on Linux by reassociating default app for text file
            & $TestFile
            # It may take time for handler to start
            Wait-FileToBePresent -File "$HOME/nativeCommandProcessor.Success" -TimeoutInSeconds 10 -IntervalInMilliseconds 100 | Should -BeTrue
            Get-Content $HOME/nativeCommandProcessor.Success | Should -BeExactly $TestFile
        }
        else {
            & $TestFile
            Wait-FileToBePresent -File $TestDrive\foo.txt -TimeoutInSeconds 10 -IntervalInMilliseconds 100 | Should -BeTrue
            Get-Content $TestDrive\foo.txt | Should -BeExactly $TestFile
        }
    }

    It "Opening a file with an unregistered extension on Windows should fail" -Skip:(!$IsWindows) {
        { $dllFile = "$PSHOME\System.Management.Automation.dll"; & $dllFile } | Should -Throw -ErrorId "NativeCommandFailed"
    }
}

Describe "Run native command from a mounted FAT-format VHD" -tags @("Feature", "RequireAdminOnWindows") {
    BeforeAll {
        if (-not $IsWindows) {
            return;
        }
        else {
            $storageModule = Get-Module -Name 'Storage' -ListAvailable -ErrorAction SilentlyContinue

            if (-not $storageModule) {
                Write-Verbose -Verbose "Storage module is not available."
                return;
            }
        }

        $vhdx = Join-Path -Path $TestDrive -ChildPath ncp.vhdx

        if (Test-Path -Path $vhdx) {
            Remove-item -Path $vhdx -Force
        }

        $create_vhdx = Join-Path -Path $TestDrive -ChildPath 'create_vhdx.txt'

        Set-Content -Path $create_vhdx -Force -Value @"
            create vdisk file="$vhdx" maximum=20 type=fixed
            select vdisk file="$vhdx"
            attach vdisk
            convert mbr
            create partition primary
            format fs=fat
            assign letter="T"
            detach vdisk
"@

        diskpart.exe /s $create_vhdx
        Mount-DiskImage -ImagePath $vhdx > $null

        Copy-Item "$env:WinDir\System32\whoami.exe" "T:\whoami.exe"
    }

    AfterAll {
        if ($IsWindows) {
            $storageModule = Get-Module -Name 'Storage' -ListAvailable -ErrorAction SilentlyContinue

            if (-not $storageModule) {
                Write-Verbose -Verbose "Storage module is not available."
                return;
            }

            Dismount-DiskImage -ImagePath $vhdx
            Remove-Item $vhdx, $create_vhdx -Force
        }
    }

    It "Should run 'whoami.exe' from FAT file system without error" -Skip:(!$IsWindows) {
        if ((Test-IsWinServer2012R2) -or (Test-IsWindows2016)) {
            Set-ItResult -Pending -Because "Marking as pending since whomai.exe is not found on T:\ on 2012R2 and 2016 after copying to VHD"
            return
        }

        $expected = & "$env:WinDir\System32\whoami.exe"
        $result = T:\whoami.exe
        $result | Should -BeExactly $expected
    }
}

Describe "Native application invocation and getting cursor position" -Tags 'CI' {
    It "Invoking a native application should not collect the cursor position" -Skip:($IsWindows) {
        $expectCmd = Get-Command expect -Type Application -ErrorAction Ignore
        $dateCmd = Get-Command date -Type Application -ErrorAction Ignore
        # if date or expect are missing mark the test as pending
        # test setup will need to ensure that these programs are present.
        $missing = @()
        if ($null -eq $expectCmd) {
            $missing += "expect"
        }
        if ($null -eq $dateCmd) {
            $missing += "date"
        }
        if ($missing.count -ne 0) {
            $message = "missing command(s) {0}" -f ($missing -join ", ")
            Set-ItResult -Pending -Because $message
        }

        $powershell = Join-Path -Path $PSHOME -ChildPath "pwsh"
        $commandString = "spawn $powershell -nopro -c /bin/date; expect eof"
        [string]$result = expect -c $commandString
        $result.IndexOf("`e[6n") | Should -Be -1 -Because $result.replace("`e","``e").replace("`u{7}","<BELL>")
    }
}
