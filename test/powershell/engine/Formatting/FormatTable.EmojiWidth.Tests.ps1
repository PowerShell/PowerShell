# Copyright (c) Microsoft Corporation.
# Licensed under the MIT License.

Describe "Format-Table emoji width (ConsoleControl.LengthInBufferCells)" -Tags "CI" {

    BeforeAll {
        # Force the ConsoleHost assembly to load by touching a public type in it.
        # Without this, [type]'Microsoft.PowerShell.ConsoleControl' returns $null
        # because pwsh running Pester hasn't loaded ConsoleHost yet.
        $hostAssembly = [Microsoft.PowerShell.ConsoleShell].Assembly
        $script:consoleControl = $hostAssembly.GetType('Microsoft.PowerShell.ConsoleControl')

        if ($null -ne $script:consoleControl) {
            $script:method = $script:consoleControl.GetMethod(
                'LengthInBufferCells',
                [System.Reflection.BindingFlags]'NonPublic,Static',
                $null,
                @([string], [int], [bool]),
                $null)
        }

        $script:cases = @(
            @{ Name = "ASCII";              Text = "hello";       Expected = 5 }
            @{ Name = "CJK";                Text = "日本語";       Expected = 6 }
            @{ Name = "Plain emoji";        Text = "💩";          Expected = 2 }
            @{ Name = "VS16 heart";         Text = "❤️";          Expected = 2 }
            @{ Name = "Skin-tone thumbs";   Text = "👍🏽";         Expected = 2 }
            @{ Name = "ZWJ family";         Text = "👨‍👩‍👧";       Expected = 2 }
            @{ Name = "US flag";            Text = "🇺🇸";          Expected = 2 }
            @{ Name = "CJK + emoji";        Text = "日💩本";       Expected = 6 }
        )
    }

    It "finds the ConsoleControl type" {
        $script:consoleControl | Should -Not -BeNullOrEmpty
    }

    It "resolves the internal LengthInBufferCells(string,int,bool) overload" {
        $script:method | Should -Not -BeNullOrEmpty
    }

    It "measures <Name> as <Expected> cells" -TestCases $script:cases {
        param($Text, $Expected)
        $actual = $script:method.Invoke($null, @($Text, 0, $false))
        $actual | Should -Be $Expected
    }
}
