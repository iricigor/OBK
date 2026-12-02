param(
    [Parameter(Mandatory)]
    [string]$AabPath,
    [Parameter(Mandatory)]
    [ValidatePattern('^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$')]
    [string]$Version,
    [Parameter(Mandatory)]
    [string]$CertificatePath,
    [string]$BundletoolPath,
    [string]$JavaSdkDirectory = $env:JAVA_HOME
)

$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\android_bundle_helpers.ps1"
$versionCode = [long]$Version.Split('.')[2] + 1
if ($versionCode -gt 2100000000) { throw 'Android version code exceeds the supported limit.' }
if (-not (Test-Path -LiteralPath $AabPath -PathType Leaf)) { throw 'The release AAB was not produced.' }
if (-not (Test-Path -LiteralPath $CertificatePath -PathType Leaf)) { throw 'The expected signing certificate was not found.' }
if ([string]::IsNullOrWhiteSpace($JavaSdkDirectory)) { throw 'Set JAVA_HOME or pass -JavaSdkDirectory.' }
$temporary = Join-Path ([IO.Path]::GetTempPath()) "obk-bundle-verification-$([guid]::NewGuid().ToString('N'))"
New-Item -ItemType Directory -Path $temporary | Out-Null
try {
    if ([string]::IsNullOrWhiteSpace($BundletoolPath)) {
        $BundletoolPath = Get-AndroidBundletool -Directory $temporary
    }
    # Trust only the caller's public release certificate, not arbitrary self-signed JARs.
    $truststore = Join-Path $temporary 'verification.p12'
    & (Join-Path $JavaSdkDirectory 'bin\keytool.exe') -importcert -noprompt -alias obk-release `
        -file $CertificatePath -keystore $truststore -storepass obk-verification
    if ($LASTEXITCODE -ne 0) { throw 'Cannot prepare the expected AAB signing certificate.' }
    $signature = & (Join-Path $JavaSdkDirectory 'bin\jarsigner.exe') -verify -strict `
        -keystore $truststore -storepass obk-verification $AabPath obk-release 2>&1
    if ($LASTEXITCODE -ne 0) { throw "Android bundle signature verification failed: $($signature -join [Environment]::NewLine)" }
    $java = Join-Path $JavaSdkDirectory 'bin\java.exe'
    $validation = & $java -jar $BundletoolPath validate "--bundle=$AabPath" 2>&1
    if ($LASTEXITCODE -ne 0) { throw "Android App Bundle validation failed: $($validation -join [Environment]::NewLine)" }
    $manifestOutput = & $java -jar $BundletoolPath dump manifest "--bundle=$AabPath" --module=base
    if ($LASTEXITCODE -ne 0) { throw 'Cannot inspect the Android bundle manifest.' }
    [xml]$manifest = $manifestOutput -join [Environment]::NewLine
    $android = 'http://schemas.android.com/apk/res/android'
    $element = $manifest.DocumentElement
    if ($element.LocalName -cne 'manifest' -or
        $element.GetAttribute('package') -cne 'online.igor.iric.obk' -or
        $element.GetAttribute('versionCode', $android) -cne "$versionCode" -or
        $element.GetAttribute('versionName', $android) -cne $Version) {
        throw 'Unexpected Android bundle package identity or release version.'
    }
    $sdk = @($element.SelectNodes('uses-sdk'))
    if ($sdk.Count -ne 1 -or $sdk[0].GetAttribute('minSdkVersion', $android) -cne '29') {
        throw 'The release AAB must support Android 10 (API 29).'
    }
    $application = @($element.SelectNodes('application'))
    if ($application.Count -ne 1 -or $application[0].GetAttribute('debuggable', $android) -cnotin @('', 'false')) {
        throw 'A debuggable AAB cannot be published as a release.'
    }
    Write-Output "Verified Android bundle $Version (version code $versionCode) with the expected release certificate."
}
finally {
    Remove-Item -LiteralPath $temporary -Recurse -Force
}
