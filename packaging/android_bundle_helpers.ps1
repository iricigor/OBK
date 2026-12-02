function Get-AndroidBundletool {
    param([Parameter(Mandatory)][string]$Directory)

    $version = '1.18.3'
    $sha256 = 'a099cfa1543f55593bc2ed16a70a7c67fe54b1747bb7301f37fdfd6d91028e29'
    $path = Join-Path $Directory "bundletool-all-$version.jar"
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        Invoke-WebRequest "https://github.com/google/bundletool/releases/download/$version/bundletool-all-$version.jar" -OutFile $path
    }
    if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ine $sha256) {
        throw 'Bundletool SHA-256 verification failed.'
    }
    return $path
}
