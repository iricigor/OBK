$AndroidRecoveryMarker = '<!-- obk-android-recovery-bridge -->'

function Get-ObkReleases {
    $pages = gh api "repos/$env:GITHUB_REPOSITORY/releases" --paginate --slurp | ConvertFrom-Json
    if ($LASTEXITCODE -ne 0) { throw 'Cannot list releases.' }
    @($pages | ForEach-Object { $_ })
}

function Get-ObkGitHubResource([string]$Path) {
    $response = (gh api "repos/$env:GITHUB_REPOSITORY/$Path" --include 2>$null) -join "`n"
    $exitCode = $LASTEXITCODE
    $response = $response.Replace("`r`n", "`n")
    $match = [regex]::Match($response, '(?s)\AHTTP/\S+ (?<status>\d{3})[^\n]*\n.*?\n\n(?<body>.*)\z')
    if (-not $match.Success) { throw "Cannot inspect GitHub resource $Path; missing HTTP response status." }
    $status = [int]$match.Groups['status'].Value
    if ($status -eq 404) {
        # GitHub's runner propagates LASTEXITCODE, even for an expected missing tag.
        $global:LASTEXITCODE = 0
        return $null
    }
    if ($exitCode -ne 0 -or $status -ne 200) { throw "Cannot inspect GitHub resource $Path (HTTP $status)." }
    $resource = $match.Groups['body'].Value | ConvertFrom-Json
    if ($null -eq $resource) { throw "Cannot inspect GitHub resource $Path; empty response." }
    $resource
}

function Get-ObkReleaseByTag([string]$Tag) {
    $release = Get-ObkGitHubResource "releases/tags/$Tag"
    if ($null -ne $release -and ($release.tag_name -cne $Tag -or $release.draft -isnot [bool])) {
        throw "Cannot verify the release identity or draft state for $Tag."
    }
    $release
}

function Get-ObkNextBuildId([object[]]$Releases, [long]$RunNumber = 0) {
    $buildId = [Math]::Max(1, $RunNumber)
    foreach ($release in $Releases) {
        if ($release.tag_name -cmatch '^v(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$') {
            $version = $null
            if (-not [version]::TryParse($release.tag_name.Substring(1), [ref]$version)) {
                throw "Invalid release version: $($release.tag_name)"
            }
            $buildId = [Math]::Max($buildId, [long]$version.Build + 1)
        }
    }
    if ($buildId -ge 2100000000) { throw 'Android version code exceeds the supported limit.' }
    $buildId
}
