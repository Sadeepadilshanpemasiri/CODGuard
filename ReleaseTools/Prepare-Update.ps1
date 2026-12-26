[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ReleaseDirectory,
    [Parameter(Mandatory)][string]$OwnerTool,
    [Parameter(Mandatory)][ValidateNotNullOrEmpty()][string]$Notes,
    [string]$PublicKey
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$release = (Resolve-Path -LiteralPath $ReleaseDirectory).Path
$ownerToolPath = (Resolve-Path -LiteralPath $OwnerTool).Path
if (-not $PublicKey) { $PublicKey = Join-Path $release 'Developer_Documentation\Update_Public_Key.pem' }
$publicKeyPath = (Resolve-Path -LiteralPath $PublicKey).Path
if ((Split-Path -Leaf $release) -notmatch '^CODGuard_LK_v(\d+\.\d+\.\d+)$') {
    throw 'Use the versioned release directory produced by Publish.ps1.'
}
$version = $Matches[1]
$installerName = "CODGuard_LK_Setup_v$version.exe"
$installer = Join-Path $release "Installer\$installerName"
$url = "https://github.com/Sadeepadilshanpemasiri/CODGuard/releases/download/v$version/$installerName"
$checksums = Get-Content -LiteralPath (Join-Path $release 'SHA256SUMS.txt')
$publishedHash = @($checksums | Where-Object {
    $_ -match ('^[a-fA-F0-9]{64}  ' + [regex]::Escape("Installer/$installerName") + '$')
})
if ($publishedHash.Count -ne 1 -or $publishedHash[0].Substring(0,64) -ne (Get-FileHash -LiteralPath $installer).Hash) {
    throw 'Installer differs from the original build checksums.'
}
$keyHash = @($checksums | Where-Object { $_ -match '^[a-fA-F0-9]{64}  Developer_Documentation/Update_Public_Key\.pem$' })
if ($keyHash.Count -gt 0 -and ($keyHash.Count -ne 1 -or $keyHash[0].Substring(0,64) -ne (Get-FileHash -LiteralPath $publicKeyPath).Hash)) {
    throw 'Update public key differs from the one recorded by the desktop build.'
}

$destination = Join-Path (Split-Path -Parent $release) "CODGuard_GitHub_Update_v$version"
if (Test-Path -LiteralPath $destination) { throw "Update bundle already exists at $destination." }
$stage = "$destination.$([Guid]::NewGuid().ToString('N')).tmp"
New-Item -ItemType Directory -Path $stage | Out-Null
try {
    $copy = Join-Path $stage $installerName
    $manifest = Join-Path $stage 'update-manifest.json'
    Copy-Item -LiteralPath $installer -Destination $copy
    if ($publishedHash[0].Substring(0,64) -ne (Get-FileHash -LiteralPath $copy).Hash) {
        throw 'Staged installer differs from the original build checksums.'
    }
    & $ownerToolPath owner-manifest $version $copy $url $manifest $Notes
    if ($LASTEXITCODE -ne 0) { throw 'Manifest signing failed.' }
    & $ownerToolPath verify-manifest $publicKeyPath $manifest $copy $version $url
    if ($LASTEXITCODE -ne 0) { throw 'Update bundle verification failed.' }
    [IO.Directory]::Move($stage,$destination)
    Write-Output "Upload the two files in $destination to GitHub Release v$version."
}
finally {
    if (Test-Path -LiteralPath $stage) {
        # The staging directory is a sibling of the resolved release and contains only these two files.
        foreach ($name in @($installerName,'update-manifest.json')) {
            $file = Join-Path $stage $name
            if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file -Force }
        }
        [IO.Directory]::Delete($stage)
    }
}
