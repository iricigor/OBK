param(
    [Parameter(Mandatory)]
    [ValidatePattern('^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$')]
    [string]$Version,
    [Parameter(Mandatory)]
    [string]$KeystorePath,
    [Parameter(Mandatory)]
    [ValidatePattern('^[a-zA-Z0-9_-]+$')]
    [string]$KeyAlias,
    [string]$OutputDirectory = (Join-Path (Split-Path $PSScriptRoot -Parent) 'dist'),
    [string]$BundletoolPath,
    [string]$AndroidSdkDirectory = $env:ANDROID_HOME,
    [string]$JavaSdkDirectory = $env:JAVA_HOME
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$versionCode = [long]$Version.Split('.')[2] + 1
if ($versionCode -gt 2100000000) { throw 'Android version code exceeds the supported limit.' }
if ([string]::IsNullOrWhiteSpace($AndroidSdkDirectory)) { throw 'Set ANDROID_HOME or pass -AndroidSdkDirectory.' }
if ([string]::IsNullOrWhiteSpace($JavaSdkDirectory)) { throw 'Set JAVA_HOME or pass -JavaSdkDirectory.' }
if (-not (Test-Path -LiteralPath $KeystorePath -PathType Leaf)) { throw 'The release keystore was not found.' }
if ([string]::IsNullOrEmpty($env:OBK_ANDROID_KEYSTORE_PASSWORD) -or [string]::IsNullOrEmpty($env:OBK_ANDROID_KEY_PASSWORD)) {
    throw 'Set OBK_ANDROID_KEYSTORE_PASSWORD and OBK_ANDROID_KEY_PASSWORD; no development signing fallback is allowed.'
}
$keytool = Join-Path $JavaSdkDirectory 'bin\keytool.exe'
$temporary = Join-Path ([IO.Path]::GetTempPath()) "obk-android-$([guid]::NewGuid().ToString('N'))"
New-Item -ItemType Directory -Path $temporary | Out-Null
try {
    $certificate = Join-Path $temporary 'signer.der'
    & $keytool -exportcert -keystore ([IO.Path]::GetFullPath($KeystorePath)) -alias $KeyAlias `
        -storepass:env OBK_ANDROID_KEYSTORE_PASSWORD -file $certificate
    if ($LASTEXITCODE -ne 0) { throw 'Cannot read the release certificate; check the keystore, alias, and store password.' }
    $certificateSha256 = (Get-FileHash -LiteralPath $certificate -Algorithm SHA256).Hash
    & $keytool -certreq -keystore ([IO.Path]::GetFullPath($KeystorePath)) -alias $KeyAlias `
        -storepass:env OBK_ANDROID_KEYSTORE_PASSWORD -keypass:env OBK_ANDROID_KEY_PASSWORD `
        -file (Join-Path $temporary 'key-check.csr')
    if ($LASTEXITCODE -ne 0) { throw 'Cannot unlock the release signing key; check the key password.' }
    # Environment passwords are not incremental inputs; discard failed/stale signing outputs.
    dotnet clean "$root\src\OBK.Android\OBK.Android.csproj" -c Release `
        "-p:AndroidSdkDirectory=$AndroidSdkDirectory" "-p:JavaSdkDirectory=$JavaSdkDirectory" `
        --nologo --verbosity quiet
    if ($LASTEXITCODE -ne 0) { throw 'Cannot clean previous Android release outputs.' }
    # AAB signing does not support env: passwords; both formats support file:.
    $storePasswordFile = Join-Path $temporary 'store-password.txt'
    $keyPasswordFile = Join-Path $temporary 'key-password.txt'
    [IO.File]::WriteAllText($storePasswordFile, $env:OBK_ANDROID_KEYSTORE_PASSWORD)
    [IO.File]::WriteAllText($keyPasswordFile, $env:OBK_ANDROID_KEY_PASSWORD)
    dotnet publish "$root\src\OBK.Android\OBK.Android.csproj" -c Release `
        "-p:AndroidSdkDirectory=$AndroidSdkDirectory" "-p:JavaSdkDirectory=$JavaSdkDirectory" `
        "-p:ApplicationDisplayVersion=$Version" "-p:ApplicationVersion=$versionCode" `
        -p:AndroidKeyStore=true `
        "-p:AndroidSigningKeyStore=$([IO.Path]::GetFullPath($KeystorePath))" "-p:AndroidSigningKeyAlias=$KeyAlias" `
        "-p:AndroidSigningStorePass=file:$storePasswordFile" "-p:AndroidSigningKeyPass=file:$keyPasswordFile" `
        "-p:PublishDir=$temporary\publish\" --nologo --verbosity minimal
    if ($LASTEXITCODE -ne 0) { throw 'Android release build/signing failed.' }
    $source = Join-Path $temporary 'publish\online.igor.iric.obk-Signed.apk'
    & "$PSScriptRoot\verify_android_release.ps1" -ApkPath $source -Version $Version `
        -CertificateSha256 $certificateSha256 -AndroidSdkDirectory $AndroidSdkDirectory -JavaSdkDirectory $JavaSdkDirectory
    $bundle = Join-Path $temporary 'publish\online.igor.iric.obk-Signed.aab'
    & "$PSScriptRoot\verify_android_bundle.ps1" -AabPath $bundle -Version $Version `
        -CertificatePath $certificate -BundletoolPath $BundletoolPath -JavaSdkDirectory $JavaSdkDirectory
    New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
    $name = "OBK-$Version-android.apk"
    $destination = Join-Path $OutputDirectory $name
    Copy-Item -LiteralPath $source -Destination $destination -Force
    $hash = (Get-FileHash -LiteralPath $destination -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $name" | Set-Content (Join-Path $OutputDirectory 'ANDROID-SHA256SUMS.txt') -Encoding ascii
    $bundleName = "OBK-$Version-android.aab"
    $bundleDestination = Join-Path $OutputDirectory $bundleName
    Copy-Item -LiteralPath $bundle -Destination $bundleDestination -Force
    $bundleHash = (Get-FileHash -LiteralPath $bundleDestination -Algorithm SHA256).Hash.ToLowerInvariant()
    "$bundleHash  $bundleName" | Set-Content (Join-Path $OutputDirectory 'ANDROID-AAB-SHA256SUMS.txt') -Encoding ascii
    Write-Output "Release APK: $destination"
    Write-Output "Release AAB: $bundleDestination"
}
finally {
    Remove-Item -LiteralPath $temporary -Recurse -Force
}
