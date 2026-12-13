$ErrorActionPreference = 'Stop'
$publish = Join-Path (Split-Path $PSScriptRoot -Parent) 'packaging\publish_google_play.ps1'
$directory = Join-Path ([IO.Path]::GetTempPath()) "obk-play-tests-$([guid]::NewGuid().ToString('N'))"
$names = @('GITHUB_EVENT_NAME', 'GITHUB_REF', 'GITHUB_REPOSITORY', 'GITHUB_WORKFLOW_REF', 'GOOGLE_PLAY_ACCESS_TOKEN')
$previous = @{}
foreach ($name in $names) { $previous[$name] = [Environment]::GetEnvironmentVariable($name) }
$calls = [Collections.Generic.List[object]]::new()
$base = 'https://androidpublisher.googleapis.com/androidpublisher/v3/applications/online.igor.iric.obk/edits'
$testVersion = '1.1.70'

function Assert($Condition, [string]$Message) {
    if (-not $Condition) { throw $Message }
}

function Reset-Scenario {
    $calls.Clear()
    $script:track = [pscustomobject]@{ track = 'internal'; releases = @() }
    $script:bundles = @()
    $script:uploadVersion = 71
    $script:uploadHash = $hash
    $script:failure = ''
}

function Invoke-RestMethod {
    param($Method, $Uri, $Headers, $ContentType, $Body, $InFile, $TimeoutSec)
    Assert ($Headers.Authorization -ceq 'Bearer offline-test-token') 'Expected the scoped access token.'
    $calls.Add([pscustomobject]@{ Method = $Method; Uri = $Uri; Body = $Body })
    if ("$Method $Uri" -ceq $failure) { throw 'Simulated Google API failure.' }
    switch -CaseSensitive ("$Method $Uri") {
        "Post $base" { return [pscustomobject]@{ id = 'test-edit' } }
        "Get $base/test-edit/tracks/internal" { return $track }
        "Get $base/test-edit/bundles" { return [pscustomobject]@{ bundles = $bundles } }
        "Post https://androidpublisher.googleapis.com/upload/androidpublisher/v3/applications/online.igor.iric.obk/edits/test-edit/bundles?uploadType=media" {
            Assert ($InFile -eq (Join-Path $directory "OBK-$testVersion-android.aab")) 'Upload must use the verified release file.'
            Assert ($ContentType -eq 'application/octet-stream') 'Expected a binary AAB upload.'
            return [pscustomobject]@{ versionCode = $uploadVersion; sha256 = $uploadHash }
        }
        "Put $base/test-edit/tracks/internal" { return $Body | ConvertFrom-Json }
        "Post ${base}/test-edit:commit?changesInReviewBehavior=ERROR_IF_IN_REVIEW" {
            return [pscustomobject]@{ id = 'test-edit' }
        }
        "Delete $base/test-edit" { return }
        default { throw "Unexpected API request: $Method $Uri" }
    }
}

function Assert-Rejected([scriptblock]$Action, [string]$Message) {
    try { & $Action }
    catch {
        if ($_.Exception.Message -notlike "*$Message*") { throw }
        return
    }
    throw "Expected rejection: $Message"
}

function Assert-Discarded {
    Assert (@($calls | Where-Object Method -EQ 'Delete').Count -eq 1) 'The uncommitted edit must be discarded.'
}

try {
    New-Item -ItemType Directory -Path $directory | Out-Null
    $bundlePath = Join-Path $directory 'OBK-1.1.70-android.aab'
    [IO.File]::WriteAllText($bundlePath, 'Fictional signed AAB bytes for offline API tests.')
    $hash = (Get-FileHash -LiteralPath $bundlePath -Algorithm SHA256).Hash.ToLowerInvariant()
    $checksumPath = Join-Path $directory 'ANDROID-AAB-SHA256SUMS.txt'
    [IO.File]::WriteAllText($checksumPath, "$hash  OBK-1.1.70-android.aab")
    $env:GITHUB_EVENT_NAME = 'push'
    $env:GITHUB_REF = 'refs/heads/main'
    $env:GITHUB_REPOSITORY = 'iricigor/OBK'
    $env:GITHUB_WORKFLOW_REF = 'iricigor/OBK/.github/workflows/release.yml@refs/heads/main'
    $env:GOOGLE_PLAY_ACCESS_TOKEN = 'offline-test-token'
    $run = { & $publish -Version '1.1.70' -Directory $directory }

    Reset-Scenario
    & $run
    $update = @($calls | Where-Object Method -EQ 'Put')
    Assert ($update.Count -eq 1) 'A first upload must update the track.'
    $body = $update[0].Body | ConvertFrom-Json
    Assert ($body.track -ceq 'internal' -and $body.releases.Count -eq 1) 'Only the internal track must change.'
    Assert ($body.releases[0].status -ceq 'completed') 'Roll out the uploaded bundle to all internal testers without an approval gate.'
    Assert ($body.releases[0].versionCodes.Count -eq 1 -and $body.releases[0].versionCodes[0] -ceq '71') 'Expected the build-ID-plus-one version code array.'
    Assert ($body.releases[0].name -ceq 'OBK 1.1.70') 'Expected the GitHub release version.'
    Assert ($body.releases[0].releaseNotes[0].text -like '*https://github.com/iricigor/OBK/releases/tag/v1.1.70*') 'Release notes must link to the matching release.'
    Assert ($calls[-1].Uri -ceq "${base}/test-edit:commit?changesInReviewBehavior=ERROR_IF_IN_REVIEW") 'Commit must reject changes while a review is in progress.'
    Assert (@($calls | Where-Object Method -EQ 'Delete').Count -eq 0) 'A successful edit must not be discarded.'

    Reset-Scenario
    $active = [pscustomobject]@{
        name = 'Keep active'; status = 'completed'; versionCodes = @('68', '69')
        releaseNotes = @([pscustomobject]@{ language = 'cs-CZ'; text = 'Existing notes' })
        inAppUpdatePriority = 2
    }
    $track.releases = @($active, [pscustomobject]@{ name = 'Old draft'; status = 'draft'; versionCodes = @('70') })
    & $run
    $body = ($calls | Where-Object Method -EQ 'Put').Body | ConvertFrom-Json
    Assert ($body.releases.Count -eq 1) 'A full rollout must supersede the old active release and draft.'
    Assert ($body.releases[0].status -ceq 'completed' -and $body.releases[0].versionCodes[0] -ceq '71') 'Expected only the new full rollout.'

    foreach ($status in @('draft', 'inProgress')) {
        Reset-Scenario
        $bundles = @([pscustomobject]@{ versionCode = 71; sha256 = $hash.ToUpperInvariant() })
        $track.releases = @($active, [pscustomobject]@{
            name = 'Maintainer notes'; status = $status; versionCodes = @('71')
            releaseNotes = @([pscustomobject]@{ language = 'cs-CZ'; text = 'Existing notes' })
            inAppUpdatePriority = 2
        })
        if ($status -eq 'inProgress') {
            $track.releases[1] | Add-Member -NotePropertyName userFraction -NotePropertyValue 0.1
        }
        & $run
        Assert (@($calls | Where-Object Uri -Like '*uploadType*').Count -eq 0) 'Promotion must reuse an identical uploaded bundle.'
        $body = ($calls | Where-Object Method -EQ 'Put').Body | ConvertFrom-Json
        Assert ($body.releases.Count -eq 1 -and $body.releases[0].status -ceq 'completed') 'Promote a matching draft or staged release to a full rollout.'
        Assert ($body.releases[0].versionCodes.Count -eq 1 -and $body.releases[0].versionCodes[0] -ceq '71') 'Promotion must keep the requested version code.'
        Assert ($body.releases[0].name -ceq 'Maintainer notes' -and $body.releases[0].inAppUpdatePriority -eq 2) 'Promotion must preserve release metadata.'
        Assert ($body.releases[0].releaseNotes[0].language -ceq 'cs-CZ' -and $body.releases[0].releaseNotes[0].text -ceq 'Existing notes') 'Promotion must preserve manually edited localized notes.'
        Assert ($null -eq $body.releases[0].PSObject.Properties['userFraction']) 'A completed release must not include a staged rollout fraction.'
        Assert ($calls[-1].Uri -ceq "${base}/test-edit:commit?changesInReviewBehavior=ERROR_IF_IN_REVIEW") 'Promotions must commit with the review-conflict safeguard.'
    }

    Reset-Scenario
    $bundles = @([pscustomobject]@{ versionCode = 71; sha256 = $hash })
    $track.releases = @([pscustomobject]@{ status = 'completed'; versionCodes = @('71') })
    & $run
    Assert (@($calls | Where-Object { $_.Method -eq 'Put' -or $_.Uri -like '*uploadType*' -or $_.Uri -like '*:commit*' }).Count -eq 0) 'An already completed identical version must remain unchanged.'
    Assert-Discarded

    Reset-Scenario
    $bundles = @([pscustomobject]@{ versionCode = 71; sha256 = $hash })
    $track.releases = @([pscustomobject]@{ status = 'halted'; versionCodes = @('71') })
    Assert-Rejected $run 'refusing to restart'
    Assert (@($calls | Where-Object { $_.Method -eq 'Put' -or $_.Uri -like '*:commit*' }).Count -eq 0) 'Never restart a halted release on retry.'
    Assert-Discarded

    Reset-Scenario
    $bundles = @([pscustomobject]@{ versionCode = 71; sha256 = $hash })
    $track.releases = @(
        [pscustomobject]@{ status = 'draft'; versionCodes = @('71') },
        [pscustomobject]@{ status = 'completed'; versionCodes = @('71') }
    )
    Assert-Rejected $run 'multiple releases'
    Assert (@($calls | Where-Object Method -EQ 'Put').Count -eq 0) 'Ambiguous release assignments must not modify the track.'
    Assert-Discarded

    foreach ($status in @('draft', 'completed')) {
        Reset-Scenario
        $bundles = @([pscustomobject]@{ versionCode = 71; sha256 = 'f' * 64 })
        $track.releases = @([pscustomobject]@{ status = $status; versionCodes = @('71') })
        Assert-Rejected $run 'different AAB'
        Assert (@($calls | Where-Object Method -EQ 'Put').Count -eq 0) 'Verify assigned bundle bytes before promoting or skipping a release.'
        Assert-Discarded
    }

    Reset-Scenario
    $bundles = @([pscustomobject]@{ versionCode = 71; sha256 = $hash })
    & $run
    Assert (@($calls | Where-Object Uri -Like '*uploadType*').Count -eq 0) 'Reuse an uploaded but unassigned identical bundle.'
    Assert (@($calls | Where-Object Method -EQ 'Put').Count -eq 1) 'An unassigned bundle still needs a rollout.'

    foreach ($stage in @("Put $base/test-edit/tracks/internal",
        "Post ${base}/test-edit:commit?changesInReviewBehavior=ERROR_IF_IN_REVIEW")) {
        Reset-Scenario
        $bundles = @([pscustomobject]@{ versionCode = 71; sha256 = $hash })
        $track.releases = @([pscustomobject]@{ status = 'draft'; versionCodes = @('71') })
        $failure = $stage
        Assert-Rejected $run 'Simulated Google API failure'
        Assert-Discarded
    }

    Reset-Scenario
    $bundles = @([pscustomobject]@{ versionCode = 71; sha256 = 'f' * 64 })
    Assert-Rejected $run 'different AAB'
    Assert (@($calls | Where-Object Method -EQ 'Put').Count -eq 0) 'Conflicting bytes must not change the track.'
    Assert-Discarded

    foreach ($status in @('draft', 'completed')) {
        Reset-Scenario
        $track.releases = @([pscustomobject]@{ status = $status; versionCodes = @('72') })
        Assert-Rejected $run 'refusing to downgrade'
        Assert ($calls.Count -eq 3) 'Reject newer versions before uploading or modifying the track.'
        Assert-Discarded
    }

    foreach ($badUpload in @('hash', 'version')) {
        Reset-Scenario
        if ($badUpload -eq 'hash') { $uploadHash = 'f' * 64 } else { $uploadVersion = 72 }
        Assert-Rejected $run 'does not match the release AAB'
        Assert (@($calls | Where-Object Method -EQ 'Put').Count -eq 0) 'Reject an unexpected upload result before changing releases.'
        Assert-Discarded
    }

    foreach ($stage in @("Get $base/test-edit/bundles",
        'Post https://androidpublisher.googleapis.com/upload/androidpublisher/v3/applications/online.igor.iric.obk/edits/test-edit/bundles?uploadType=media',
        "Put $base/test-edit/tracks/internal",
        "Post ${base}/test-edit:commit?changesInReviewBehavior=ERROR_IF_IN_REVIEW")) {
        Reset-Scenario
        $failure = $stage
        Assert-Rejected $run 'Simulated Google API failure'
        Assert-Discarded
    }

    Reset-Scenario
    $failure = "Post $base"
    Assert-Rejected $run 'Simulated Google API failure'
    Assert ($calls.Count -eq 1) 'A failed edit creation must not attempt upload or commit.'

    Reset-Scenario
    [IO.File]::WriteAllText($checksumPath, "$('f' * 64)  OBK-1.1.70-android.aab")
    Assert-Rejected $run 'Final AAB checksum'
    Assert ($calls.Count -eq 0) 'Checksum rejection must precede all API calls.'
    [IO.File]::WriteAllText($checksumPath, "$hash  OBK-1.1.70-android.aab")

    foreach ($entry in @(
        @{ Name = 'GITHUB_EVENT_NAME'; Value = 'pull_request' },
        @{ Name = 'GITHUB_REF'; Value = 'refs/heads/unreviewed' },
        @{ Name = 'GITHUB_REPOSITORY'; Value = 'other/OBK' },
        @{ Name = 'GITHUB_WORKFLOW_REF'; Value = 'iricigor/OBK/.github/workflows/other.yml@refs/heads/main' }
    )) {
        Reset-Scenario
        $saved = [Environment]::GetEnvironmentVariable($entry.Name)
        [Environment]::SetEnvironmentVariable($entry.Name, $entry.Value)
        Assert-Rejected $run 'require the OBK main-branch Release workflow'
        Assert ($calls.Count -eq 0) 'Untrusted origins must never contact Google.'
        [Environment]::SetEnvironmentVariable($entry.Name, $saved)
    }
    Reset-Scenario
    $env:GOOGLE_PLAY_ACCESS_TOKEN = ''
    Assert-Rejected $run 'GOOGLE_PLAY_ACCESS_TOKEN is required'
    Assert ($calls.Count -eq 0) 'Missing authentication must never contact Google.'
    $env:GOOGLE_PLAY_ACCESS_TOKEN = 'offline-test-token'
    Assert-Rejected { & $publish -Version '1.1.2100000000' -Directory $directory } 'exceeds the supported limit'
    Assert ($calls.Count -eq 0) 'Invalid version codes must never contact Google.'

    $testVersion = '1.2.90'
    $bundlePath = Join-Path $directory "OBK-$testVersion-android.aab"
    [IO.File]::WriteAllText($bundlePath, 'Fictional 1.2 AAB for offline notes verification.')
    $hash = (Get-FileHash -LiteralPath $bundlePath -Algorithm SHA256).Hash.ToLowerInvariant()
    [IO.File]::WriteAllText($checksumPath, "$hash  OBK-$testVersion-android.aab")
    Reset-Scenario
    $uploadVersion = 91
    & $publish -Version $testVersion -Directory $directory
    $body = ($calls | Where-Object Method -EQ 'Put').Body | ConvertFrom-Json
    . (Join-Path (Split-Path $PSScriptRoot -Parent) 'packaging\release_version_helpers.ps1')
    $notes = Get-ObkSeriesNotes $testVersion
    Assert ($body.releases[0].releaseNotes[0].text -ceq $notes.Highlights) 'Play must use the exact versioned GitHub highlights.'
    Assert ($notes.Highlights.Length -le 500) 'Play highlights must stay within the actual 500-character limit.'
    Assert ($body.releases[0].versionCodes[0] -ceq '91') 'The minor bump must retain build-ID-plus-one Android version codes.'
    Write-Output 'Google Play internal rollout tests passed.'
}
finally {
    foreach ($name in $names) { [Environment]::SetEnvironmentVariable($name, $previous[$name]) }
    Remove-Item -LiteralPath $directory -Recurse -Force
}
