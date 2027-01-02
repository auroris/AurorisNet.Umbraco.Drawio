BeforeAll {
    $check = Join-Path $PSScriptRoot 'Test-DrawioLicense.ps1'
    $terms = Join-Path $PSScriptRoot '../external/drawio-terms'
    $current = (Get-ChildItem -LiteralPath $terms -Directory | Sort-Object { [version] $_.Name } | Select-Object -Last 1).FullName

    # Replaces text in a file of the source, and fails when the file does not hold it.
    function Edit-Source([string] $path, [string] $old, [string] $new) {
        $file = Join-Path $source $path
        $text = [IO.File]::ReadAllText($file)
        $text.Contains($old) | Should -BeTrue -Because "$path should hold '$old'"
        [IO.File]::WriteAllText($file, $text.Replace($old, $new))
    }
    function Invoke-Check([string] $accepted = $terms) { (& $check -Source $source -Accepted $accepted 6>&1) -join "`n" }
}

Describe "Checking draw.io's license terms" {
    BeforeEach {
        # The accepted files stand for a later draw.io release.
        $source = Join-Path $TestDrive ([guid]::NewGuid().ToString('N'))
        Copy-Item -LiteralPath $current -Destination $source -Recurse
        Set-Content -LiteralPath (Join-Path $source 'VERSION') '99.0.0'
    }

    It 'passes a release that changes only its version, supported browsers and line endings' {
        Edit-Source 'README.md' 'Chrome 123+' 'Chrome 140+'
        $license = Join-Path $source 'LICENSE'
        [IO.File]::WriteAllText($license, [IO.File]::ReadAllText($license).Replace("`n", "`r`n") + "`r`n`r`n")
        Set-Content -LiteralPath (Join-Path $source 'src/main/webapp/licenses.js') '// Not terms'
        Invoke-Check | Should -BeLike 'draw.io 99.0.0 keeps the license terms*'
        $LASTEXITCODE | Should -Be 0
    }

    It 'blocks another license and names the clause' {
        # The clause that draw.io added to its license in November 2024.
        Edit-Source 'LICENSE' '   END OF TERMS AND CONDITIONS' "  10. None of the Work may be used in any form as part of an integration`n      with Jira products.`n`n   END OF TERMS AND CONDITIONS"
        $report = Invoke-Check
        $LASTEXITCODE | Should -Be 1
        $report | Should -BeLike '*LICENSE changed:*+*None of the Work may be used in any form as part of an integration with Jira products.*Stay on the draw.io release*'
        $report | Should -Not -BeLike '*README.md*changed*'
    }

    It 'blocks new terms in the README' {
        Edit-Source 'README.md' 'This repository is a test version of draw.io' 'Production use needs a paid license. This repository is a test version of draw.io'
        Invoke-Check | Should -BeLike '*README.md changed:*+ Production use needs a paid license.*'
        $LASTEXITCODE | Should -Be 1
    }

    It 'blocks a license file that came or went' {
        Set-Content -LiteralPath (Join-Path $source 'src/main/webapp/LICENSE-COMMERCIAL.txt') 'Contact sales.'
        Remove-Item -LiteralPath (Join-Path $source 'src/main/webapp/templates/LICENSE')
        $report = Invoke-Check
        $LASTEXITCODE | Should -Be 1
        $report | Should -BeLike '*src/main/webapp/templates/LICENSE is gone.*'
        $report | Should -BeLike '*src/main/webapp/LICENSE-COMMERCIAL.txt is new:*Contact sales.*'
    }

    It 'passes each set of terms that was accepted' {
        $accepted = Join-Path $TestDrive ([guid]::NewGuid().ToString('N'))
        Copy-Item -LiteralPath $terms -Destination $accepted -Recurse
        Edit-Source 'README.md' 'A paid production version is available' 'A production version is available'
        Invoke-Check $accepted | Out-Null
        $LASTEXITCODE | Should -Be 1
        & $check -Source $source -Accepted $accepted -Accept 6>$null
        Invoke-Check $accepted | Should -BeLike '*accepted with 99.0.0.'
        $LASTEXITCODE | Should -Be 0
        # The release that the submodule still has keeps passing.
        Copy-Item -LiteralPath $current -Destination ($source = Join-Path $TestDrive 'pinned') -Recurse
        Set-Content -LiteralPath (Join-Path $source 'VERSION') '33.0.9'
        Invoke-Check $accepted | Should -BeLike 'draw.io 33.0.9 keeps the license terms*'
    }
}
