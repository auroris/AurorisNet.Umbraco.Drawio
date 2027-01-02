BeforeAll {
    $sync = Join-Path $PSScriptRoot 'Sync-DrawioFork.ps1'
    $terms = Join-Path $PSScriptRoot '../external/drawio-terms'
    $current = (Get-ChildItem -LiteralPath $terms -Directory | Sort-Object { [version] $_.Name } | Select-Object -Last 1).FullName
    $env:GITHUB_REPOSITORY = 'owner/repository'
    $env:GITHUB_REPOSITORY_OWNER = 'owner'

    # Commits the upstream folder as a release.
    function New-Release([string] $version, [switch] $Untagged) {
        Set-Content -LiteralPath "$upstream/VERSION" $version
        git -C $upstream add --all
        git -C $upstream -c user.name=test -c user.email=test@example.com commit --quiet --allow-empty --message $version
        if (-not $Untagged) { git -C $upstream tag "v$version" }
        git -C $upstream rev-parse HEAD
    }
    function Invoke-Sync { (& $sync -Upstream "file://$upstream" -Fork "file://$fork" 6>&1) -join "`n" }
    function Get-ForkCommit([string] $ref) { git -C $fork rev-parse --verify --quiet $ref }
}

Describe 'Bringing the fork up to date' {
    BeforeEach {
        $folder = Join-Path $TestDrive ([guid]::NewGuid().ToString('N'))
        $upstream = "$folder/upstream"
        $fork = "$folder/fork"
        Copy-Item -LiteralPath $current -Destination (New-Item -ItemType Directory -Path $folder) -Recurse
        Rename-Item -LiteralPath "$folder/$(Split-Path $current -Leaf)" 'upstream'
        git -C $upstream init --quiet --initial-branch dev
        $first = New-Release '40.0.9'
        git clone --quiet --bare $upstream $fork

        # Stands for GitHub's issues.
        $issues = [Collections.Generic.List[object]]::new()
        function gh {
            $global:LASTEXITCODE = 0
            if ($args[1] -eq 'list') { return ConvertTo-Json -InputObject @($issues) }
            $body = Get-Content -LiteralPath $args[[array]::IndexOf($args, '--body-file') + 1] -Raw
            $issues.Add(@{ number = $issues.Count + 1; title = $args[[array]::IndexOf($args, '--title') + 1]; body = $body })
        }
    }

    It 'moves the branch to the newest release and adds its tag' {
        New-Release '40.0.10' | Out-Null
        $second = New-Release '40.1.0'
        New-Release '40.2.0' -Untagged | Out-Null
        Invoke-Sync | Should -BeLike '*The fork now has v40.1.0.'
        Get-ForkCommit 'refs/heads/dev' | Should -Be $second
        Get-ForkCommit 'refs/tags/v40.1.0' | Should -Be $second
        Invoke-Sync | Should -BeLike '*The fork already has v40.1.0.'
        $issues | Should -HaveCount 0
    }

    It 'leaves the fork alone and opens one issue when the terms change' {
        Set-Content -LiteralPath "$upstream/LICENSE" 'Commercial license. Ask @sales. ~~~~~~'
        New-Release '41.0.0' | Out-Null
        Invoke-Sync | Out-Null
        $LASTEXITCODE | Should -Be 0
        New-Release '41.0.1' | Out-Null
        Invoke-Sync | Should -BeLike '*Issue 1 already reports these terms.'
        Get-ForkCommit 'refs/heads/dev' | Should -Be $first
        Get-ForkCommit 'refs/tags/v41.0.0' | Should -BeNullOrEmpty
        $issues | Should -HaveCount 1
        $issues[0].title | Should -Be 'draw.io v41.0.0 changes its license terms'
        $issues[0].body | Should -BeLike '*LICENSE changed:*+ Commercial license.*+ Ask @sales.*'
        ([regex]::Matches($issues[0].body, '~~~~~~')).Count | Should -Be 2

        Set-Content -LiteralPath "$upstream/LICENSE" 'Yet another license.'
        New-Release '41.0.2' | Out-Null
        Invoke-Sync | Out-Null
        $issues | Should -HaveCount 2
    }

    It 'adds only the tag when the fork already has the release' {
        $second = New-Release '40.1.0'
        $ahead = New-Release '40.1.0' -Untagged
        git -C $fork fetch --quiet --no-tags $upstream dev:dev
        Invoke-Sync | Should -BeLike '*The fork now has v40.1.0.'
        Get-ForkCommit 'refs/heads/dev' | Should -Be $ahead
        Get-ForkCommit 'refs/tags/v40.1.0' | Should -Be $second
    }

    It 'keeps the fork when draw.io moves a tag or rewrites its history' {
        New-Release '40.0.11' -Untagged | Out-Null
        git -C $upstream tag --force v40.0.9 | Out-Null
        { Invoke-Sync } | Should -Throw '*moved its tag v40.0.9*'

        git -C $upstream checkout --quiet --orphan rewritten
        New-Release '40.1.0' | Out-Null
        { Invoke-Sync } | Should -Throw '*has rewritten its history*'
        Get-ForkCommit 'refs/heads/dev' | Should -Be $first
        Get-ForkCommit 'refs/tags/v40.1.0' | Should -BeNullOrEmpty
    }
}
