$AndroidRecoveryMarker = '<!-- obk-android-recovery-bridge -->'

function Get-ObkReleases {
    $pages = gh api "repos/$env:GITHUB_REPOSITORY/releases" --paginate --slurp | ConvertFrom-Json
    if ($LASTEXITCODE -ne 0) { throw 'Cannot list releases.' }
    @($pages | ForEach-Object { $_ })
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
