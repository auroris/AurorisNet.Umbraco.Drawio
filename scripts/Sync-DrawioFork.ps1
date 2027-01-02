#Requires -Version 7.0
<#
.SYNOPSIS
Brings the fork of draw.io up to draw.io's newest release, unless that release changes the license.

.DESCRIPTION
Finds draw.io's newest release tag and checks its LICENSE file with Test-DrawioLicense.ps1.

With the accepted license, it moves the fork's branch forward to the release and adds the release's tag. It never forces a
push: a tag that upstream has moved, or a release that does not build on the fork's branch, stops it with an error.

With another license, it leaves the fork as it is and opens an issue in this repository. Later releases with the same
license open no further issue, also after the issue is closed.

.PARAMETER Upstream
The address of draw.io's own repository.

.PARAMETER Fork
The address to push to.

.PARAMETER Branch
The branch that draw.io releases from.
#>
param(
    [string] $Upstream = 'https://github.com/jgraph/drawio.git',
    [Parameter(Mandatory)][string] $Fork,
    [string] $Branch = 'dev'
)
$ErrorActionPreference = 'Stop'

<#
.SYNOPSIS
Runs git and throws when it fails.
#>
function Invoke-Git {
    git @args
    if ($LASTEXITCODE -ne 0) { throw "git $($args -join ' ') failed." }
}

<#
.SYNOPSIS
Returns the commit of each release tag in a repository, by tag name.
#>
function Get-Releases([string] $repository) {
    $releases = @{}
    foreach ($line in Invoke-Git ls-remote --tags $repository 'v*') {
        # An annotated tag has a second line, ending in ^{}, that names its commit.
        if ($line -match '^(\w+)\s+refs/tags/(v\d+\.\d+\.\d+)(\^\{\})?$' -and ($Matches[3] -or -not $releases[$Matches[2]])) {
            $releases[$Matches[2]] = $Matches[1]
        }
    }
    $releases
}

$releases = Get-Releases $Upstream
$tag = $releases.Keys | Sort-Object { [version] $_.Substring(1) } | Select-Object -Last 1
if (-not $tag) { throw "$Upstream has no release tags." }
$commit = $releases[$tag]
Write-Host "draw.io's newest release is $tag, commit $commit."

$work = Join-Path ([IO.Path]::GetTempPath()) "drawio-$([guid]::NewGuid().ToString('N'))"
try {
    Invoke-Git init --quiet $work
    Invoke-Git -C $work fetch --quiet --depth 1 $Upstream "refs/tags/$tag`:refs/tags/$tag"
    Invoke-Git -C $work checkout --quiet $tag

    $report = @(& (Join-Path $PSScriptRoot 'Test-DrawioLicense.ps1') -Source $work)
    if ($LASTEXITCODE -ne 0) {
        $report | Write-Host
        # Names the new license, so that later releases with the same one open no further issue.
        $license = Join-Path $work 'LICENSE'
        $mark = "drawio-license-$((Test-Path -LiteralPath $license) ? (Invoke-Git hash-object $license) : 'removed')"
        $reported = gh issue list --state all --limit 1000 --json number,body
        if ($LASTEXITCODE -ne 0) { throw 'Could not read the issues.' }
        $known = $reported | ConvertFrom-Json | Where-Object { $_.body -like "*$mark*" } | Select-Object -First 1
        if ($known) { Write-Host "Issue $($known.number) already reports this license."; exit 0 }
        $file = Join-Path $work 'issue.md'
        @(
            "[draw.io $tag](https://github.com/jgraph/drawio/tree/$tag) changed or removed its LICENSE file. The fork and the package stay on the release they have until someone checks in."
            ''
            "[What to do now](https://github.com/$env:GITHUB_REPOSITORY/blob/main/docs/drawio-license.md)"
            ''
            "<!-- $mark -->"
        ) | Set-Content -LiteralPath $file -Encoding utf8
        gh issue create --title "draw.io $tag changed its license" --body-file $file --assignee $env:GITHUB_REPOSITORY_OWNER
        if ($LASTEXITCODE -ne 0) { throw 'Could not open the issue.' }
        exit 0
    }

    $held = (Get-Releases $Fork)[$tag]
    if ($held -eq $commit) { Write-Host "The fork already has $tag."; exit 0 }
    if ($held) { throw "draw.io moved its tag $tag from $held to $commit. The fork keeps its own." }

    # A push needs the whole history.
    Invoke-Git -C $work fetch --quiet --unshallow $Upstream "refs/tags/$tag"
    Invoke-Git -C $work fetch --quiet $Fork "refs/heads/$Branch`:refs/fork"
    $refs = @("refs/tags/$tag")
    git -C $work merge-base --is-ancestor $commit refs/fork
    # The fork can be ahead of the release, by commits that draw.io has not released.
    if ($LASTEXITCODE -ne 0) {
        git -C $work merge-base --is-ancestor refs/fork $commit
        if ($LASTEXITCODE -ne 0) { throw "draw.io $tag does not build on the fork's $Branch branch, so draw.io has rewritten its history. The fork stays as it is." }
        $refs += "$commit`:refs/heads/$Branch"
    }
    Invoke-Git -C $work push --atomic $Fork @refs
    Write-Host "The fork now has $tag."
    exit 0
}
finally { Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction Ignore }
