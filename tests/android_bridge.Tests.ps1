$ErrorActionPreference = 'Stop'
$stage = Join-Path (Split-Path $PSScriptRoot -Parent) 'packaging\stage_android_bridge.ps1'
$calls = [Collections.Generic.List[string]]::new()
$releases = @([pscustomobject]@{ tag_name = 'v1.1.58'; target_commitish = 'old'; draft = $false })
$hash = 'b' * 64
$checksum = "$hash  OBK-1.0.59-android.apk"
$uploadFails = $false
$previousSha = $env:GITHUB_SHA
$originVariables = @('GITHUB_EVENT_NAME', 'GITHUB_REF', 'GITHUB_REPOSITORY', 'GITHUB_WORKFLOW_REF')
$previousOrigin = @{}
foreach ($name in $originVariables) { $previousOrigin[$name] = [Environment]::GetEnvironmentVariable($name) }
$workflow = Microsoft.PowerShell.Management\Get-Content `
    (Join-Path (Split-Path $PSScriptRoot -Parent) '.github\workflows\android-release.yml') -Raw
$guardMatch = [regex]::Match($workflow, '(?s)(?<guard>          \$recovery = .*?)          foreach')
if (-not $guardMatch.Success) { throw 'Cannot find the Android signing origin guard.' }
$originGuard = [scriptblock]::Create([regex]::Replace($guardMatch.Groups['guard'].Value, '(?m)^          ', ''))

function Get-FileHash {
    param([string]$LiteralPath, [string]$Algorithm)
    [pscustomobject]@{ Hash = $hash }
}

function Get-Content {
    param([string]$LiteralPath, [switch]$Raw)
    $checksum
}

function gh {
    $calls.Add(($args -join ' '))
    $global:LASTEXITCODE = 0
    if ($args[0] -eq 'api') {
        return ConvertTo-Json -InputObject @(@($releases)) -Depth 10 -Compress
    }
    if ($args[1] -eq 'upload' -and $uploadFails) { $global:LASTEXITCODE = 1 }
}

function Assert-Rejected([scriptblock]$Action, [string]$Message) {
    $calls.Clear()
    try { & $Action }
    catch {
        if ($_.Exception.Message -notlike "*$Message*") { throw }
        if (@($calls | Where-Object { $_ -like 'release create *' -or $_ -like 'release edit *' }).Count) {
            throw 'Rejected staging must not create or publish a release.'
        }
        $global:LASTEXITCODE = 0
        return
    }
    throw "Expected rejection: $Message"
}

try {
    $env:GITHUB_EVENT_NAME = 'push'
    $env:GITHUB_REF = 'refs/heads/main'
    $env:GITHUB_REPOSITORY = 'iricigor/OBK'
    $env:GITHUB_WORKFLOW_REF = 'iricigor/OBK/.github/workflows/release.yml@refs/heads/main'
    & $originGuard
    $env:GITHUB_EVENT_NAME = 'workflow_dispatch'
    Assert-Rejected { & $originGuard } 'Production Android signing requires'
    $env:GITHUB_WORKFLOW_REF = 'iricigor/OBK/.github/workflows/android-recovery.yml@refs/heads/main'
    & $originGuard
    $env:GITHUB_REF = 'refs/heads/unreviewed'
    Assert-Rejected { & $originGuard } 'Production Android signing requires'
    $env:GITHUB_REF = 'refs/heads/main'
    $env:GITHUB_REPOSITORY = 'other/OBK'
    Assert-Rejected { & $originGuard } 'Production Android signing requires'
    $env:GITHUB_REPOSITORY = 'iricigor/OBK'
    $env:GITHUB_EVENT_NAME = 'pull_request'
    Assert-Rejected { & $originGuard } 'Production Android signing requires'
    $env:GITHUB_SHA = 'a' * 40
    & $stage -Version '1.0.59'
    $create = @($calls | Where-Object { $_ -like 'release create *' })
    if ($create.Count -ne 1 -or $create[0] -notlike '*v1.0.59*--draft*obk-android-recovery-bridge*') {
        throw 'A bridge must be an explicitly marked 1.0 draft.'
    }
    $upload = @($calls | Where-Object { $_ -like 'release upload *' })
    if ($upload.Count -ne 1 -or $upload[0] -notlike '*OBK-1.0.59-android.apk*ANDROID-SHA256SUMS.txt*') {
        throw 'The bridge needs the exact asset names recognized by legacy readers.'
    }
    if (@($calls | Where-Object { $_ -like 'release edit *' -or $_ -like '*--latest*' }).Count) {
        throw 'Staging must never publish a bridge or change latest.'
    }

    $bridge = [pscustomobject]@{
        tag_name = 'v1.0.59'; target_commitish = $env:GITHUB_SHA; draft = $true
        body = '<!-- obk-android-recovery-bridge -->'
    }
    $releases += $bridge
    $calls.Clear()
    & $stage -Version '1.0.59'
    if (@($calls | Where-Object { $_ -like 'release create *' }).Count) { throw 'A staging retry must reuse its draft.' }
    $bridge.draft = $false
    Assert-Rejected { & $stage -Version '1.0.59' } 'Cannot overwrite'
    $bridge.draft = $true
    $bridge.target_commitish = 'c' * 40
    Assert-Rejected { & $stage -Version '1.0.59' } 'Cannot overwrite'
    $bridge.target_commitish = $env:GITHUB_SHA
    $bridge.body = ''
    Assert-Rejected { & $stage -Version '1.0.59' } 'Cannot overwrite'
    $bridge.body = '<!-- obk-android-recovery-bridge -->'
    $releases += [pscustomobject]@{ tag_name = 'v1.1.60'; target_commitish = 'new'; draft = $true }
    Assert-Rejected { & $stage -Version '1.0.59' } 'must exceed'
    $releases = @($releases | Where-Object tag_name -NE 'v1.1.60')
    $checksum = "$('c' * 64)  OBK-1.0.59-android.apk"
    Assert-Rejected { & $stage -Version '1.0.59' } 'Final APK checksum'
    $checksum = "$hash  OBK-1.0.59-android.apk"
    $uploadFails = $true
    Assert-Rejected { & $stage -Version '1.0.59' } 'release remains draft'
    Write-Output 'Android bridge staging tests passed.'
}
finally {
    $env:GITHUB_SHA = $previousSha
    foreach ($name in $originVariables) { [Environment]::SetEnvironmentVariable($name, $previousOrigin[$name]) }
}
