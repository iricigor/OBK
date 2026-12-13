param(
    [Parameter(Mandatory)]
    [ValidatePattern('^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$')]
    [string]$Version,
    [string]$Directory = (Join-Path (Split-Path $PSScriptRoot -Parent) 'dist')
)

$ErrorActionPreference = 'Stop'
if ($env:GITHUB_EVENT_NAME -cne 'push' -or
    $env:GITHUB_REF -cne 'refs/heads/main' -or
    $env:GITHUB_REPOSITORY -cne 'iricigor/OBK' -or
    $env:GITHUB_WORKFLOW_REF -cne 'iricigor/OBK/.github/workflows/release.yml@refs/heads/main') {
    throw 'Google Play uploads require the OBK main-branch Release workflow.'
}
if ([string]::IsNullOrWhiteSpace($env:GOOGLE_PLAY_ACCESS_TOKEN)) {
    throw 'GOOGLE_PLAY_ACCESS_TOKEN is required; authenticate with the Android Publisher OAuth scope.'
}
. "$PSScriptRoot\release_version_helpers.ps1"
$notes = Get-ObkSeriesNotes $Version
$versionCode = [long]$Version.Split('.')[2] + 1
if ($versionCode -gt 2100000000) { throw 'Android version code exceeds the supported limit.' }
$name = "OBK-$Version-android.aab"
$bundlePath = Join-Path $Directory $name
$hash = (Get-FileHash -LiteralPath $bundlePath -Algorithm SHA256).Hash.ToLowerInvariant()
$checksum = Get-Content -LiteralPath (Join-Path $Directory 'ANDROID-AAB-SHA256SUMS.txt') -Raw
if ($checksum.Trim() -cne "$hash  $name") {
    throw 'Final AAB checksum does not match ANDROID-AAB-SHA256SUMS.txt.'
}

$headers = @{ Authorization = "Bearer $env:GOOGLE_PLAY_ACCESS_TOKEN" }
$base = 'https://androidpublisher.googleapis.com/androidpublisher/v3/applications/online.igor.iric.obk/edits'
$edit = Invoke-RestMethod -Method Post -Uri $base -Headers $headers -ContentType 'application/json' -Body '{}' -TimeoutSec 60
if ([string]::IsNullOrWhiteSpace($edit.id)) { throw 'Google Play did not return an edit ID.' }
$editUri = "$base/$([uri]::EscapeDataString($edit.id))"
$committed = $false
try {
    $track = Invoke-RestMethod -Method Get -Uri "$editUri/tracks/internal" -Headers $headers -TimeoutSec 60
    if ($track.track -cne 'internal') { throw 'Google Play returned an unexpected track.' }
    $releases = @($track.releases | Where-Object { $null -ne $_ })
    foreach ($release in $releases) {
        if ($release.status -cnotin @('draft', 'completed', 'inProgress', 'halted')) {
            throw 'Google Play returned an unexpected release status.'
        }
        foreach ($code in $release.versionCodes) {
            if ([long]$code -gt $versionCode) {
                throw 'A newer internal-testing version already exists; refusing to downgrade it.'
            }
        }
    }

    $bundles = Invoke-RestMethod -Method Get -Uri "$editUri/bundles" -Headers $headers -TimeoutSec 60
    $existing = @($bundles.bundles | Where-Object { $_.versionCode -eq $versionCode })
    if ($existing.Count -gt 1) { throw 'Google Play returned duplicate bundle version codes.' }
    if ($existing.Count -eq 1) {
        if ($existing[0].sha256 -ine $hash) { throw 'The uploaded version code belongs to a different AAB.' }
    } else {
        $uploadUri = $editUri.Replace('/androidpublisher/v3/', '/upload/androidpublisher/v3/') + '/bundles?uploadType=media'
        $uploaded = Invoke-RestMethod -Method Post -Uri $uploadUri -Headers $headers `
            -ContentType 'application/octet-stream' -InFile $bundlePath -TimeoutSec 600
        if ($uploaded.versionCode -ne $versionCode -or $uploaded.sha256 -ine $hash) {
            throw 'Google Play upload version code or SHA-256 does not match the release AAB.'
        }
    }

    $matching = @($releases | Where-Object { $_.versionCodes -contains "$versionCode" })
    if ($matching.Count -gt 1) { throw 'Google Play returned multiple releases containing the requested version code.' }
    if ($matching.Count -eq 1 -and $matching[0].status -ceq 'completed') {
        Write-Output "Google Play internal testing already has a completed rollout for version code $versionCode; leaving its release unchanged."
        return
    }
    if ($matching.Count -eq 1 -and $matching[0].status -ceq 'halted') {
        throw 'The requested internal-testing release is halted; refusing to restart it automatically.'
    }
    if ($matching.Count -eq 1) {
        $rollout = $matching[0]
        $rollout.status = 'completed'
        # These fields are invalid for completed releases.
        $rollout.PSObject.Properties.Remove('userFraction')
        $rollout.PSObject.Properties.Remove('countryTargeting')
    } else {
        $rollout = @{
            name = "OBK $Version"
            versionCodes = @("$versionCode")
            status = 'completed'
            releaseNotes = @(@{ language = 'en-US'; text = $(if ($null -ne $notes) { $notes.Highlights }
                else { "OBK $Version. Release details: https://github.com/iricigor/OBK/releases/tag/v$Version" }) })
        }
    }
    $body = @{ track = 'internal'; releases = @($rollout) } | ConvertTo-Json -Depth 20 -Compress
    $null = Invoke-RestMethod -Method Put -Uri "$editUri/tracks/internal" -Headers $headers `
        -ContentType 'application/json; charset=utf-8' -Body $body -TimeoutSec 60
    # Do not commit while a review is already in progress.
    $null = Invoke-RestMethod -Method Post `
        -Uri "${editUri}:commit?changesInReviewBehavior=ERROR_IF_IN_REVIEW" `
        -Headers $headers -TimeoutSec 60
    $committed = $true
    Write-Output "Requested full Google Play internal-testing rollout for OBK $Version (version code $versionCode). Google processing or review may delay availability."
}
finally {
    if (-not $committed) {
        try {
            $null = Invoke-RestMethod -Method Delete -Uri $editUri -Headers $headers -TimeoutSec 60
        } catch {
            Write-Warning "Could not discard Google Play edit $($edit.id): $($_.Exception.Message)"
        }
    }
}
