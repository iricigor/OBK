$ErrorActionPreference = 'Stop'
$publisher = Join-Path (Split-Path $PSScriptRoot -Parent) 'packaging\publish_release.ps1'
$calls = [Collections.Generic.List[string]]::new()
$windowsHash = 'a' * 64
$androidHash = 'b' * 64
$bundleHash = 'e' * 64
$version = '1.0.7'
$androidChecksum = "$androidHash  OBK-$version-android.apk"
$missingApk = $false
$missingAab = $false
$invalidAabChecksum = $false
$uploadFails = $false
$published = $false
$thumbprint = 'd' * 40
$signatureStatus = 'Valid'
$latestBody = ''
$latestFails = $false
$noLatest = $false

function Get-Item {
    param([string]$LiteralPath, [string]$ErrorAction)
    [pscustomobject]@{ FullName = $LiteralPath; VersionInfo = [pscustomobject]@{ ProductName = 'OBK'; ProductVersion = $version } }
}

function Get-AuthenticodeSignature {
    param([string]$LiteralPath, [string]$ErrorAction)
    [pscustomobject]@{
        Status = $signatureStatus; SignatureType = 'Authenticode'
        SignerCertificate = [pscustomobject]@{ Thumbprint = $thumbprint }
        TimeStamperCertificate = [pscustomobject]@{}
    }
}

function Get-FileHash {
    param([string]$LiteralPath, [string]$Algorithm)
    if ($LiteralPath.EndsWith('.apk')) {
        if ($missingApk) { throw 'Missing APK' }
        return [pscustomobject]@{ Hash = $androidHash }
    }
    if ($LiteralPath.EndsWith('.aab')) {
        if ($missingAab) { throw 'Missing AAB' }
        return [pscustomobject]@{ Hash = $bundleHash }
    }
    [pscustomobject]@{ Hash = $windowsHash }
}

function Get-Content {
    param([string]$LiteralPath, [switch]$Raw)
    if ($LiteralPath.EndsWith('ANDROID-SHA256SUMS.txt')) { return $androidChecksum }
    if ($LiteralPath.EndsWith('ANDROID-AAB-SHA256SUMS.txt')) {
        $hash = if ($invalidAabChecksum) { 'f' * 64 } else { $bundleHash }
        return "$hash  OBK-$version-android.aab"
    }
    "$windowsHash  OBK-$version-windows-x64-setup.exe"
}

function gh {
    $calls.Add(($args -join ' '))
    $global:LASTEXITCODE = 0
    if ($args[0] -eq 'api') {
        if ($latestFails) {
            $global:LASTEXITCODE = 1
            return '{"status":"403"}'
        }
        if ($noLatest) {
            $global:LASTEXITCODE = 1
            return '{"status":"404"}'
        }
        return @{ body = $latestBody } | ConvertTo-Json
    }
    if ($args[1] -eq 'view') { return @{ isDraft = (-not $published) } | ConvertTo-Json }
    if ($args[1] -eq 'upload' -and $uploadFails) { $global:LASTEXITCODE = 1 }
}

function Assert-Rejected([scriptblock]$Action, [string]$Message) {
    try { & $Action }
    catch {
        if ($_.Exception.Message -notlike "*$Message*") { throw }
        return
    }
    throw "Expected rejection: $Message"
}

& $publisher -Version '1.0.7'
$upload = @($calls | Where-Object { $_ -like 'release upload *' })
if ($upload.Count -ne 1 -or $upload[0] -notlike '*OBK-1.0.7-windows-x64-setup.exe*SHA256SUMS.txt*OBK-1.0.7-android.apk*ANDROID-SHA256SUMS.txt*OBK-1.0.7-android.aab*ANDROID-AAB-SHA256SUMS.txt*') {
    throw 'Installer, APK, AAB, and their checksum files must be uploaded.'
}
if ($calls[-1] -notlike 'release edit *--draft=false*') { throw 'Publication must follow upload.' }
if ($calls[-1] -like '*--latest=false*') { throw 'Normal releases should become latest outside recovery.' }

$calls.Clear()
$latestBody = '<!-- obk-android-recovery-bridge -->'
& $publisher -Version $version
if ($calls[-1] -notlike '*--latest=false') { throw 'An active bridge must retain the latest slot.' }
$latestBody = ''
$calls.Clear()
$latestFails = $true
Assert-Rejected { & $publisher -Version $version } 'Cannot inspect the latest release'
if (@($calls | Where-Object { $_ -like 'release edit *' }).Count) {
    throw 'Failed latest inspection must not displace a recovery bridge.'
}
$latestFails = $false
$noLatest = $true
& $publisher -Version $version
if ($calls[-1] -notlike '*--latest') { throw 'The first release may become latest.' }
$noLatest = $false

$calls.Clear()
$version = '1.1.47'
$androidChecksum = "$androidHash  OBK-$version-android.apk"
& $publisher -Version $version -SignWindowsRelease -WindowsCertificateThumbprint $thumbprint
$upload = @($calls | Where-Object { $_ -like 'release upload *' })
if ($upload.Count -ne 1 -or $upload[0] -notlike '*v1.1.47*OBK-1.1.47-windows-x64-setup.exe*OBK-1.1.47-android.apk*') {
    throw 'The 1.1 release must retain its full version in tags and both asset names.'
}
$version = '1.0.7'
$androidChecksum = "$androidHash  OBK-$version-android.apk"

foreach ($futureVersion in @('1.2.59', '2.0.60')) {
    $version = $futureVersion
    $androidChecksum = "$androidHash  OBK-$version-android.apk"
    & $publisher -Version $version -SignWindowsRelease -WindowsCertificateThumbprint $thumbprint
    if ($calls[-1] -notlike "*v$version*--latest") { throw 'Future numeric versions must publish normally.' }
}
$version = '1.0.7'
$androidChecksum = "$androidHash  OBK-$version-android.apk"

$calls.Clear()
& $publisher -Version '1.0.7' -SignWindowsRelease -WindowsCertificateThumbprint $thumbprint
if ($calls[-1] -notlike 'release edit *--draft=false*') { throw 'Valid Windows signing must allow publication.' }
$calls.Clear()
$signatureStatus = 'NotSigned'
Assert-Rejected {
    & $publisher -Version '1.0.7' -SignWindowsRelease -WindowsCertificateThumbprint $thumbprint
} 'Invalid embedded Authenticode signature'
if ($calls.Count) { throw 'Invalid Windows signature must block all release operations.' }
$signatureStatus = 'Valid'

$calls.Clear()
$missingApk = $true
Assert-Rejected { & $publisher -Version '1.0.7' } 'Missing APK'
if ($calls.Count) { throw 'Missing APK must block all release operations.' }
$missingApk = $false
$androidChecksum = "$('c' * 64)  OBK-1.0.7-android.apk"
Assert-Rejected { & $publisher -Version '1.0.7' } 'Final APK checksum'
if ($calls.Count) { throw 'Invalid APK checksum must block all release operations.' }
$androidChecksum = "$androidHash  OBK-1.0.7-android.apk"
$missingAab = $true
Assert-Rejected { & $publisher -Version '1.0.7' } 'Missing AAB'
if ($calls.Count) { throw 'Missing AAB must block all release operations.' }
$missingAab = $false
$invalidAabChecksum = $true
Assert-Rejected { & $publisher -Version '1.0.7' } 'Final AAB checksum'
if ($calls.Count) { throw 'Invalid AAB checksum must block all release operations.' }
$invalidAabChecksum = $false
$uploadFails = $true
Assert-Rejected { & $publisher -Version '1.0.7' } 'release remains draft'
if (@($calls | Where-Object { $_ -like 'release edit *' }).Count) { throw 'Failed upload must not publish a partial release.' }
$uploadFails = $false
$calls.Clear()
$published = $true
Assert-Rejected { & $publisher -Version '1.0.7' } 'published release must not be overwritten'
if (@($calls | Where-Object { $_ -like 'release upload *' -or $_ -like 'release edit *' }).Count) {
    throw 'Published releases must not be modified.'
}
Write-Output 'Release publication tests passed.'
