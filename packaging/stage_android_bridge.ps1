param(
    [Parameter(Mandatory)]
    [ValidatePattern('^1\.0\.(0|[1-9][0-9]*)$')]
    [string]$Version
)

$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\release_version_helpers.ps1"
if ($env:GITHUB_SHA -cnotmatch '^[a-f0-9]{40}$') { throw 'An exact source commit is required.' }
$tag = "v$Version"
$releases = @(Get-ObkReleases)
$existing = @($releases | Where-Object tag_name -CEQ $tag)
if ($existing.Count -gt 1) { throw 'Multiple releases use the bridge tag.' }
if ($existing.Count -eq 1 -and ($existing[0].draft -ne $true -or
    $existing[0].target_commitish -cne $env:GITHUB_SHA -or
    $existing[0].body -notlike "*$AndroidRecoveryMarker*")) {
    throw 'Cannot overwrite a published, unrelated or differently sourced bridge.'
}
$next = Get-ObkNextBuildId -Releases @($releases | Where-Object tag_name -CNE $tag)
if (([version]$Version).Build -lt $next) { throw 'Bridge build ID must exceed all existing release build IDs.' }
$apk = ".\dist\OBK-$Version-android.apk"
$hash = (Get-FileHash -LiteralPath $apk -Algorithm SHA256).Hash.ToLowerInvariant()
if ((Get-Content -LiteralPath '.\dist\ANDROID-SHA256SUMS.txt' -Raw).Trim() -cne "$hash  OBK-$Version-android.apk") {
    throw 'Final APK checksum does not match ANDROID-SHA256SUMS.txt.'
}
if ($existing.Count -eq 0) {
    $notes = @"
$AndroidRecoveryMarker
Compatibility bridge for Android readers whose updater only recognizes 1.0 releases.
Install over the existing release app; do not uninstall or reset accounts/archives.
The fixed Android updater discovers normal releases independently of the legacy latest slot.

Staged only: publication and the temporary recovery window require maintainer approval.
While this bridge is latest, normal publishing preserves that slot. Older Windows/Android
readers may need to download the normal release manually during the recovery window.
Windows installers and normal Android releases: https://github.com/iricigor/OBK/releases
See docs/TECHNICAL.md for verification, activation and closing the window.
"@
    gh release create $tag --repo $env:GITHUB_REPOSITORY --target $env:GITHUB_SHA --draft `
        --title "OBK $tag Android recovery bridge" --notes $notes
    if ($LASTEXITCODE -ne 0) { throw 'Cannot create the draft Android bridge.' }
}
gh release upload $tag $apk '.\dist\ANDROID-SHA256SUMS.txt' --repo $env:GITHUB_REPOSITORY --clobber
if ($LASTEXITCODE -ne 0) { throw 'Cannot upload bridge assets; release remains draft.' }
Write-Output "Staged $tag as a draft only. Publication and changing latest require separate approval."
