#Requires -Version 7.0
<#
.SYNOPSIS
Brings the fork of draw.io up to draw.io's newest release, unless that release changes the license terms.

.DESCRIPTION
Finds draw.io's newest release tag and compares its terms with external/drawio-terms, through Test-DrawioLicense.ps1.

With the accepted terms, it moves the fork's branch forward to the release and adds the release's tag. It never forces a
push: a tag that upstream has moved, or a release that does not build on the fork's branch, stops it with an error.

With other terms, it leaves the fork as it is and opens an issue in this repository that shows what changed. Later
releases with the same terms open no further issue, also after the issue is closed.

.PARAMETER Upstream
The address of draw.io's own repository.

.PARAMETER Fork
The address to push to. Empty only checks the terms.

.PARAMETER Branch
The branch that draw.io releases from.
#>
param(
    [string] $Upstream = 'https://github.com/jgraph/drawio.git',
    [string] $Fork = '',
    [string] $Branch = 'dev',
    [string] $Accepted = (Join-Path $PSScriptRoot '../external/drawio-terms')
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

    $report = @(& (Join-Path $PSScriptRoot 'Test-DrawioLicense.ps1') -Source $work -Accepted $Accepted)
    if ($LASTEXITCODE -ne 0) {
        $report | Write-Host
        # The first line names the release. The rest is the same for each later release with these terms.
        $changes = @($report | Select-Object -Skip 1 | Where-Object { $_ -notlike '::*' }) -join "`n"
        $mark = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($changes))).Substring(0, 16)
        $mark = "drawio-terms-$($mark.ToLowerInvariant())"
        $known = gh issue list --state all --limit 1000 --json number,body | ConvertFrom-Json | Where-Object { $_.body -like "*$mark*" } | Select-Object -First 1
        if ($LASTEXITCODE -ne 0) { throw 'Could not read the issues.' }
        if ($known) { Write-Host "Issue $($known.number) already reports these terms."; exit 0 }
        $file = Join-Path $work 'issue.md'
        # GitHub takes 65536 characters.
        if ($changes.Length -gt 50000) { $changes = $changes.Substring(0, 50000) + "`n[The workflow run shows the rest.]" }
        # A fence of tildes keeps upstream's text from being read as Markdown, links or mentions.
        @(
            "draw.io $tag has other license terms than the ones this project accepted. The fork and the package stay on the release they have."
            ''
            '~~~~~~text'
            $changes.Trim().Replace('~~~~~~', '')
            '~~~~~~'
            ''
            "[What to do now](https://github.com/$env:GITHUB_REPOSITORY/blob/main/docs/drawio-license.md#when-the-terms-change)"
            ''
            "<!-- $mark -->"
        ) | Set-Content -LiteralPath $file -Encoding utf8
        gh issue create --title "draw.io $tag changes its license terms" --body-file $file --assignee $env:GITHUB_REPOSITORY_OWNER
        if ($LASTEXITCODE -ne 0) { throw 'Could not open the issue.' }
        exit 0
    }

    if (-not $Fork) { Write-Host 'There is no fork to bring up to date.'; exit 0 }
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
