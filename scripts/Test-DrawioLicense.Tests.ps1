Describe "Checking draw.io's license" {
    BeforeEach {
        $check = Join-Path $PSScriptRoot 'Test-DrawioLicense.ps1'
        $source = New-Item -ItemType Directory -Path (Join-Path $TestDrive ([guid]::NewGuid().ToString('N')))
        Set-Content -LiteralPath "$source/VERSION" '99.0.0'
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot '../external/drawio-LICENSE') -Destination "$source/LICENSE"
    }

    It 'passes the accepted license, whatever its line endings' {
        [IO.File]::WriteAllText("$source/LICENSE", [IO.File]::ReadAllText("$source/LICENSE").Replace("`n", "`r`n"))
        & $check -Source $source 6>$null
        $LASTEXITCODE | Should -Be 0
    }

    It 'stops at a changed license and shows the change' {
        Add-Content -LiteralPath "$source/LICENSE" "`nProduction use needs a paid license."
        (& $check -Source $source) -join "`n" | Should -BeLike '*+Production use needs a paid license.*draw.io changed its LICENSE file.*'
        $LASTEXITCODE | Should -Be 1
    }

    It 'stops when the license is gone' {
        Remove-Item -LiteralPath "$source/LICENSE"
        & $check -Source $source | Should -BeLike '*draw.io removed its LICENSE file.*'
        $LASTEXITCODE | Should -Be 1
    }
}
