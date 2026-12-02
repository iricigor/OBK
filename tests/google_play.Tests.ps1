$ErrorActionPreference = 'Stop'
$publish = Join-Path (Split-Path $PSScriptRoot -Parent) 'packaging\publish_google_play.ps1'
$directory = Join-Path ([IO.Path]::GetTempPath()) "obk-play-tests-$([guid]::NewGuid().ToString('N'))"
$names = @('GITHUB_EVENT_NAME', 'GITHUB_REF', 'GITHUB_REPOSITORY', 'GITHUB_WORKFLOW_REF', 'GOOGLE_PLAY_ACCESS_TOKEN')
$previous = @{}
foreach ($name in $names) { $previous[$name] = [Environment]::GetEnvironmentVariable($name) }
$calls = [Collections.Generic.List[object]]::new()
$base = 'https://androidpublisher.googleapis.com/androidpublisher/v3/applications/online.igor.iric.obk/edits'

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
            Assert ($InFile -eq (Join-Path $directory 'OBK-1.1.70-android.aab')) 'Upload must use the verified release file.'
            Assert ($ContentType -eq 'application/octet-stream') 'Expected a binary AAB upload.'
            return [pscustomobject]@{ versionCode = $uploadVersion; sha256 = $uploadHash }
        }
        "Put $base/test-edit/tracks/internal" { return $Body | ConvertFrom-Json }
        "Post ${base}/test-edit:commit?changesNotSentForReview=true&changesInReviewBehavior=ERROR_IF_IN_REVIEW" {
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
    Assert ($body.releases[0].status -ceq 'draft') 'Never roll out the uploaded bundle.'
    Assert ($body.releases[0].versionCodes.Count -eq 1 -and $body.releases[0].versionCodes[0] -ceq '71') 'Expected the build-ID-plus-one version code array.'
    Assert ($body.releases[0].name -ceq 'OBK 1.1.70') 'Expected the GitHub release version.'
    Assert ($body.releases[0].releaseNotes[0].text -like '*https://github.com/iricigor/OBK/releases/tag/v1.1.70*') 'Draft notes must link to the matching release.'
    Assert ($calls[-1].Uri -ceq "${base}/test-edit:commit?changesNotSentForReview=true&changesInReviewBehavior=ERROR_IF_IN_REVIEW") 'Commit must not send pending changes for review or cancel a review.'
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
    Assert ($body.releases.Count -eq 2) 'Replace only the old draft, preserving the active release.'
    Assert (($body.releases[0] | ConvertTo-Json -Depth 10 -Compress) -ceq ($active | ConvertTo-Json -Depth 10 -Compress)) 'Retain the active release and all its metadata exactly.'
    Assert ($body.releases[1].status -ceq 'draft' -and $body.releases[1].versionCodes[0] -ceq '71') 'Expected the new draft.'

    foreach ($status in @('draft', 'completed', 'inProgress', 'halted')) {
        Reset-Scenario
        $bundles = @([pscustomobject]@{ versionCode = 71; sha256 = $hash.ToUpperInvariant() })
        $track.releases = @([pscustomobject]@{ status = $status; versionCodes = @('71') })
        & $run
        Assert (@($calls | Where-Object { $_.Method -eq 'Put' -or $_.Uri -like '*uploadType*' -or $_.Uri -like '*:commit*' }).Count -eq 0) 'An already assigned identical version must remain unchanged, regardless of rollout state.'
        Assert-Discarded
    }

    Reset-Scenario
    $bundles = @([pscustomobject]@{ versionCode = 71; sha256 = $hash })
    & $run
    Assert (@($calls | Where-Object Uri -Like '*uploadType*').Count -eq 0) 'Reuse an uploaded but unassigned identical bundle.'
    Assert (@($calls | Where-Object Method -EQ 'Put').Count -eq 1) 'An unassigned bundle still needs a draft.'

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
        "Post ${base}/test-edit:commit?changesNotSentForReview=true&changesInReviewBehavior=ERROR_IF_IN_REVIEW")) {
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
    Write-Output 'Google Play draft release tests passed.'
}
finally {
    foreach ($name in $names) { [Environment]::SetEnvironmentVariable($name, $previous[$name]) }
    Remove-Item -LiteralPath $directory -Recurse -Force
}
