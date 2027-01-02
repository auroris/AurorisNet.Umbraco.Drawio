#Requires -Version 7.0
<#
.SYNOPSIS
Fails when draw.io's LICENSE file is not the accepted one.

.DESCRIPTION
Compares LICENSE in a draw.io source folder with external/drawio-LICENSE. When the file was changed or removed, it
prints what changed and exits with 1. docs/drawio-license.md says what to do then.

.PARAMETER Source
The draw.io source to check. Defaults to the external/drawio submodule.
#>
param([string] $Source = (Join-Path $PSScriptRoot '../external/drawio'))
$ErrorActionPreference = 'Stop'

if (-not (Test-Path -LiteralPath (Join-Path $Source 'VERSION'))) { throw "$Source holds no draw.io source. Run: git submodule update --init --depth 1" }
$license = Join-Path $Source 'LICENSE'
if (Test-Path -LiteralPath $license) {
    git --no-pager diff --no-index --ignore-cr-at-eol (Join-Path $PSScriptRoot '../external/drawio-LICENSE') $license
    if ($LASTEXITCODE -eq 0) { Write-Host 'draw.io has the accepted license.'; exit 0 }
    $problem = 'draw.io changed its LICENSE file.'
}
else { $problem = 'draw.io removed its LICENSE file.' }
$problem += ' Stay on the release that main has. See docs/drawio-license.md.'
$env:GITHUB_ACTIONS ? "::error::$problem" : $problem
exit 1
