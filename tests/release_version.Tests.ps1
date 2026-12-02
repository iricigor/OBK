$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$workflow = Get-Content (Join-Path $root '.github\workflows\release.yml') -Raw
$match = [regex]::Match($workflow, '(?ms)^        run: \|\r?\n(?<script>.*?)^  build:')
if (-not $match.Success) { throw 'Cannot find the release version-selection script.' }
$selectVersion = [scriptblock]::Create([regex]::Replace($match.Groups['script'].Value, '(?m)^          ', ''))
$releases = @()
$unlisted = @()
$reservedTags = @()
$lookupFailure = 0
$lookups = [Collections.Generic.List[string]]::new()
$temporary = Join-Path ([IO.Path]::GetTempPath()) "obk-version-test-$([guid]::NewGuid().ToString('N'))"
$names = @('GITHUB_OUTPUT', 'GITHUB_RUN_NUMBER', 'GITHUB_SHA', 'GITHUB_REPOSITORY', 'SIGNPATH_ENABLED')
$previous = @{}
foreach ($name in $names) { $previous[$name] = [Environment]::GetEnvironmentVariable($name) }

function gh {
    $global:LASTEXITCODE = 0
    if ($args -contains '--paginate') {
        return ConvertTo-Json -InputObject @(@($releases)) -Depth 10 -Compress
    }
    if ($args -notcontains '--include') { throw 'Direct lookups must include the HTTP status.' }
    $path = $args[1]
    $lookups.Add($path)
    if ($lookupFailure -ne 0) {
        $global:LASTEXITCODE = 1
        return "HTTP/2.0 $lookupFailure Error`nContent-Type: application/json`n`n{}"
    }
    if ($path -cmatch '^repos/iricigor/OBK/releases/tags/(v[0-9.]+)$') {
        $tag = $Matches[1]
        $found = @(@($unlisted) + @($releases) | Where-Object tag_name -CEQ $tag)
        if ($found.Count -gt 0) {
            $body = $found[0] | ConvertTo-Json -Depth 10 -Compress
            return "HTTP/2.0 200 OK`nContent-Type: application/json`n`n$body"
        }
    } elseif ($path -cmatch '^repos/iricigor/OBK/git/ref/tags/(v[0-9.]+)$') {
        $tag = $Matches[1]
        if ($reservedTags -ccontains $tag) {
            return "HTTP/2.0 200 OK`nContent-Type: application/json`n`n{`"ref`":`"refs/tags/$tag`"}"
        }
    } else {
        throw "Unexpected GitHub lookup: $path"
    }
    $global:LASTEXITCODE = 1
    "HTTP/2.0 404 Not Found`nContent-Type: application/json`n`n{`"message`":`"Not Found`"}"
}

function Assert-Version([string]$Expected, [bool]$Published) {
    Remove-Item -LiteralPath $temporary -ErrorAction SilentlyContinue
    & $selectVersion
    $output = Get-Content -LiteralPath $temporary
    if ($output -notcontains "version=$Expected" -or
        $output -notcontains "published=$($Published.ToString().ToLowerInvariant())") {
        throw "Unexpected version-selection output: $output"
    }
}

function Assert-Rejected([string]$Message) {
    try { & $selectVersion }
    catch {
        if ($_.Exception.Message -notlike "*$Message*") { throw }
        return
    }
    throw "Expected rejection: $Message"
}

try {
    $env:GITHUB_OUTPUT = $temporary
    $env:GITHUB_RUN_NUMBER = '47'
    $env:GITHUB_SHA = 'current'
    $env:GITHUB_REPOSITORY = 'iricigor/OBK'
    $env:SIGNPATH_ENABLED = 'false'
    $releases = @([pscustomobject]@{ tag_name = 'v1.0.46'; target_commitish = 'old'; draft = $false })
    Assert-Version '1.1.47' $false
    Assert-Version '1.1.47' $false
    $releases = @([pscustomobject]@{ tag_name = 'v1.1.47'; target_commitish = 'current'; draft = $true })
    $env:GITHUB_RUN_NUMBER = '48'
    Assert-Version '1.1.47' $false
    $releases[0].draft = $false
    Assert-Version '1.1.47' $true
    foreach ($tag in @('v0.1.12', 'v1.0.46')) {
        $releases = @([pscustomobject]@{ tag_name = $tag; target_commitish = 'current'; draft = $false })
        Assert-Version $tag.Substring(1) $true
    }
    $releases = @([pscustomobject]@{ tag_name = 'v1.0.46'; target_commitish = 'current'; draft = $true })
    Assert-Version '1.0.46' $false
    $releases += [pscustomobject]@{ tag_name = 'v1.1.47'; target_commitish = 'current'; draft = $true }
    Assert-Rejected 'Multiple releases'
    $releases = @([pscustomobject]@{ tag_name = 'v1.1.48'; target_commitish = 'other'; draft = $true })
    Assert-Version '1.1.49' $false
    $env:GITHUB_RUN_NUMBER = '59'
    $releases = @(
        [pscustomobject]@{ tag_name = 'v1.1.58'; target_commitish = 'old'; draft = $false },
        [pscustomobject]@{
            tag_name = 'v1.0.59'; target_commitish = 'current'; draft = $true
            body = '<!-- obk-android-recovery-bridge -->'
        }
    )
    Assert-Version '1.1.60' $false
    $releases[1].draft = $false
    Assert-Version '1.1.60' $false
    $releases += [pscustomobject]@{ tag_name = 'v1.1.60'; target_commitish = 'current'; draft = $false }
    Assert-Version '1.1.60' $true
    $releases = @([pscustomobject]@{ tag_name = 'v2.0.90'; target_commitish = 'old'; draft = $false })
    Assert-Version '1.1.91' $false
    $releases = @([pscustomobject]@{ tag_name = 'v2.0.2099999999'; target_commitish = 'old'; draft = $false })
    Assert-Rejected 'version code exceeds'

    $env:GITHUB_RUN_NUMBER = '66'
    $releases = @([pscustomobject]@{ tag_name = 'v1.1.65'; target_commitish = 'old'; draft = $false })
    $unlisted = @([pscustomobject]@{ tag_name = 'v1.1.66'; target_commitish = 'previous'; draft = $false })
    $lookups.Clear()
    Assert-Version '1.1.67' $false
    if ($lookups -notcontains 'repos/iricigor/OBK/releases/tags/v1.1.66' -or
        $lookups -notcontains 'repos/iricigor/OBK/git/ref/tags/v1.1.67' -or $LASTEXITCODE -ne 0) {
        throw 'An omitted published release must be checked directly; explicit absence must not fail the workflow.'
    }
    $unlisted += [pscustomobject]@{ tag_name = 'v1.1.67'; target_commitish = 'other'; draft = $true }
    $reservedTags = @('v1.1.68')
    Assert-Version '1.1.69' $false

    $unlisted[1].target_commitish = 'current'
    Assert-Version '1.1.67' $false
    $unlisted[1].draft = $false
    Assert-Version '1.1.67' $true
    $unlisted[1] | Add-Member -NotePropertyName body -NotePropertyValue '<!-- obk-android-recovery-bridge -->'
    Assert-Version '1.1.69' $false

    foreach ($status in @(401, 403, 429, 500)) {
        $lookupFailure = $status
        Assert-Rejected "HTTP $status"
    }
    $lookupFailure = 0
    $reservedTags = @()
    $releases = @([pscustomobject]@{ tag_name = 'v1.1.67'; target_commitish = 'current'; draft = $true })
    $unlisted = @([pscustomobject]@{ tag_name = 'v1.1.67'; target_commitish = 'current'; draft = $false })
    Assert-Version '1.1.67' $true
    $unlisted[0].target_commitish = 'other'
    Assert-Rejected 'Cannot verify the existing release'

    $releases = @()
    $unlisted = @()
    $env:GITHUB_RUN_NUMBER = '2099999999'
    $unlisted = @([pscustomobject]@{ tag_name = 'v1.1.2099999999'; target_commitish = 'other'; draft = $false })
    Assert-Rejected 'version code exceeds'
    Write-Output 'Release version tests passed: continuing IDs, direct collision checks, tag reservations, reruns, lookup failures, and overflow rejection.'
}
finally {
    foreach ($name in $names) { [Environment]::SetEnvironmentVariable($name, $previous[$name]) }
    Remove-Item -LiteralPath $temporary -ErrorAction SilentlyContinue
}
