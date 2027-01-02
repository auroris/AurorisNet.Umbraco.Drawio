#Requires -Version 7.0
<#
.SYNOPSIS
Fails when draw.io's license terms differ from the ones the project has accepted.

.DESCRIPTION
Reads the terms of a draw.io source folder: its README.md, and each license, notice or copying file in any folder. Each
folder below external/drawio-terms holds one accepted set of the same files, named after the draw.io release it was
taken from. The check passes when the source's terms match one of the sets. Otherwise it prints each file and sentence
that differs from the newest set, and exits with 1.

Line breaks, spacing and the README's list of supported browsers are left out of the comparison. Every other part of
the README counts, because draw.io has put its terms in several of its sections.

docs/drawio-license.md says what to do when the check fails.

.PARAMETER Source
The draw.io source to check. Defaults to the external/drawio submodule.

.PARAMETER Accepted
The folder with the accepted sets.

.PARAMETER Accept
Records the source's terms as accepted instead of checking them. Only after the owner has read and agreed to them.
#>
param(
    [string] $Source = (Join-Path $PSScriptRoot '../external/drawio'),
    [string] $Accepted = (Join-Path $PSScriptRoot '../external/drawio-terms'),
    [switch] $Accept
)
$ErrorActionPreference = 'Stop'

# File names that state terms, such as LICENSE, LICENSE-commercial.txt and NOTICE. Pictures and scripts can have such
# names too, so only text files count.
$termsName = '^[^.]*(licen[cs]e|copying|notice|eula|terms|commercial)[^.]*(\.(txt|md|html?|rst|pdf))?$'

<#
.SYNOPSIS
Returns the sentences of a file in order, without the differences that carry no meaning.
#>
function Get-Sentences([string] $file) {
    $text = [IO.File]::ReadAllText($file) -replace '\r\n?', "`n"
    if ((Split-Path $file -Leaf) -eq 'README.md') { $text = $text -replace '(?ms)^#+ Supported Browsers\s*$.*?(?=^#|\z)' }
    $text -split '\n\s*\n|(?m)^(?=\s*(?:#|>|-) )' | ForEach-Object { ($_ -replace '\s+', ' ').Trim() -split '(?<=[.!?]) (?=[A-Z])' } | Where-Object { $_ }
}

<#
.SYNOPSIS
Returns the terms in a folder: a path, relative to the folder, and the file's sentences.
#>
function Get-Terms([string] $folder) {
    $folder = (Resolve-Path -LiteralPath $folder).Path
    $terms = [ordered]@{}
    $files = Get-ChildItem -LiteralPath $folder -File -Recurse | Where-Object { $_.Name -match $termsName }
    # The README comes last, so that a changed license file leads the report.
    $paths = @($files.FullName | Sort-Object) + @(Join-Path $folder 'README.md' | Where-Object { Test-Path -LiteralPath $_ })
    $paths | Where-Object { $_ } | ForEach-Object {
        $terms[[IO.Path]::GetRelativePath($folder, $_).Replace('\', '/')] = @(Get-Sentences $_)
    }
    $terms
}

<#
.SYNOPSIS
Describes each file whose terms differ, with the sentences that went and came. Returns nothing when all are the same.
#>
function Compare-Terms($accepted, $found) {
    foreach ($path in @($accepted.Keys) + @($found.Keys) | Select-Object -Unique) {
        if (-not $found.Contains($path)) { "$path is gone."; continue }
        if (-not $accepted.Contains($path)) { "$path is new:"; $found[$path] | Select-Object -First 20 | ForEach-Object { "  + $_" }; continue }
        if (($accepted[$path] -join "`n") -ceq ($found[$path] -join "`n")) { continue }
        "$path changed:"
        # The new sentences first.
        $changes = @(Compare-Object $accepted[$path] $found[$path] -CaseSensitive | Sort-Object SideIndicator -Descending -Stable)
        if ($changes) { $changes | ForEach-Object { "  $($_.SideIndicator -eq '<=' ? '-' : '+') $($_.InputObject)" } }
        else { '  The same sentences stand in another order.' }
    }
}

$versionFile = Join-Path $Source 'VERSION'
if (-not (Test-Path -LiteralPath $versionFile)) { throw "$Source holds no draw.io source. Run: git submodule update --init --depth 1" }
$version = (Get-Content -LiteralPath $versionFile -Raw).Trim()
$found = Get-Terms $Source

if ($Accept) {
    $target = Join-Path $Accepted $version
    if (Test-Path -LiteralPath $target) { throw "$target already holds the terms accepted for draw.io $version." }
    foreach ($path in $found.Keys) {
        $file = Join-Path $target $path
        New-Item -ItemType Directory -Path (Split-Path $file) -Force | Out-Null
        Copy-Item -LiteralPath (Join-Path $Source $path) -Destination $file
    }
    Write-Host "Recorded the terms of draw.io $version as accepted."
    exit 0
}

$sets = @(Get-ChildItem -LiteralPath $Accepted -Directory | Sort-Object { [version] $_.Name })
if (-not $sets) { throw "$Accepted holds no accepted terms." }
foreach ($set in $sets) {
    $differences = @(Compare-Terms (Get-Terms $set.FullName) $found)
    if (-not $differences) {
        Write-Host "draw.io $version keeps the license terms accepted with $($set.Name)."
        exit 0
    }
}

$newest = $sets[-1].Name
"draw.io $version has other license terms than the ones accepted with $newest."
''
$differences
''
"Stay on the draw.io release that main has. See docs/drawio-license.md before accepting these terms."
if ($env:GITHUB_ACTIONS) { "::error title=draw.io changed its license terms::draw.io $version has other terms than the ones accepted with $newest. Stay on the release that main has; docs/drawio-license.md says what to do." }
exit 1
