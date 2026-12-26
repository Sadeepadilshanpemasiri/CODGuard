[CmdletBinding()]
param(
    [string]$Publisher = 'CODGuard LK',
    [string]$OutputRoot,
    [string]$PublicKey,
    [string]$PortalPublicKey,
    [string]$InnoCompiler,
    [string]$SigningThumbprint,
    [string]$TimestampUrl,
    [string]$SignTool = 'signtool.exe',
    [switch]$PortableOnly
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
Add-Type -AssemblyName System.IO.Compression.FileSystem
$project = Split-Path -Parent $PSScriptRoot
$version = ([xml](Get-Content -LiteralPath (Join-Path $project 'CODGuard.Desktop\CODGuard.Desktop.csproj') -Raw)).Project.PropertyGroup.Version
if($version -notmatch '^\d+\.\d+\.\d+$'){throw 'Desktop project requires a three-part release version.'}
$runtime = '10.0.16'
if (-not $OutputRoot) { $OutputRoot = Join-Path $project 'artifacts' }
if ($Publisher -notmatch '^[\p{L}\p{N} .,()&_-]{2,100}$') { throw 'Enter a valid publisher display name.' }
$output = Join-Path ([IO.Path]::GetFullPath($OutputRoot)) "CODGuard_LK_v$version"
if (Test-Path -LiteralPath $output) { throw "Release already exists at $output. Choose a new output root." }
if (-not $PortableOnly -and -not $InnoCompiler) {
    $candidates = @(
        (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe'),
        (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe')
    )
    $InnoCompiler = $candidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    if (-not $InnoCompiler) { throw 'Supply the path to the Inno Setup 6 compiler, or choose -PortableOnly.' }
}
if ($SigningThumbprint -and ($SigningThumbprint -notmatch '^[0-9A-Fa-f]{40}$' -or $TimestampUrl -notmatch '^https://')) {
    throw 'Use a certificate store thumbprint and an HTTPS RFC 3161 timestamp URL.'
}
$dotnet = Join-Path $project '.sdk\dotnet.exe'
if (-not (Test-Path -LiteralPath $dotnet)) { $dotnet = 'dotnet.exe' }
$stage = Join-Path ([IO.Path]::GetTempPath()) ('CODGuardBuild-'+[Guid]::NewGuid().ToString('N'))
$publish = Join-Path $stage 'app'
$source = Join-Path $stage 'source'
New-Item -ItemType Directory -Path $publish,$source | Out-Null

function Run-Tool([string]$Executable,[string[]]$ArgumentList) {
    & $Executable @ArgumentList
    if ($LASTEXITCODE -ne 0) { throw "Tool failed with exit code $LASTEXITCODE ($Executable)." }
}
function Sign-Artifact([string]$Path) {
    if (-not $SigningThumbprint) { return }
    Run-Tool $SignTool @('sign','/sha1',$SigningThumbprint,'/fd','SHA256','/tr',$TimestampUrl,'/td','SHA256',$Path)
    Run-Tool $SignTool @('verify','/pa',$Path)
}
function Test-Payload([string]$Path) {
    $items = @(Get-ChildItem -LiteralPath $Path -Recurse -File)
    $blocked = @($items | Where-Object { $_.Name -match '(?i)(\.cgkey$|\.codguard$|\.sqlite($|-)|\.db$|\.cgbackup$|\.pfx$|\.p12$|\.pdb$|^\.env|^trial\.dat$|^demo\.mode$|^appsettings\..*\.json$)' })
    if ($blocked.Count) { throw "Unexpected restricted file: $($blocked[0].Name)" }
    foreach ($item in $items | Where-Object { $_.Extension -in '.cs','.json','.xml','.config','.pem','.dll','.ps1','.md','.iss' -and $_.Length -lt 10MB }) {
        $data = [Text.Encoding]::UTF8.GetString([IO.File]::ReadAllBytes($item.FullName))
        if ($data -match '-----BEGIN (?:ENCRYPTED |RSA |EC )?PRIVATE KEY-----\r?\n[A-Za-z0-9+/]{32}' -or $data -match '-----BEGIN OPENSSH PRIVATE KEY-----\r?\n[A-Za-z0-9+/]{32}') {
            throw "Embedded private-key material detected in $($item.Name)."
        }
    }
}

Push-Location $project
try {
    $arguments = @('publish','CODGuard.Desktop\CODGuard.Desktop.csproj','-c','Release','-r','win-x64','--self-contained','true',
        "-p:RuntimeFrameworkVersion=$runtime",'-p:PublishSingleFile=false','-p:DebugType=None','-p:DebugSymbols=false','-o',$publish)
    if ($PublicKey) {
        $keyPath = Join-Path $stage 'Update_Public_Key.pem'
        Copy-Item -LiteralPath (Resolve-Path -LiteralPath $PublicKey).Path -Destination $keyPath
        $arguments += "-p:CODGuardPublicKey=$keyPath"
    }
    if ($PortalPublicKey) {
        $portalKeyPath = (Resolve-Path -LiteralPath $PortalPublicKey).Path
        $arguments += "-p:CODGuardPortalPublicKey=$portalKeyPath"
    }
    Run-Tool $dotnet $arguments
    foreach ($required in @('CODGuard LK.exe','coreclr.dll','hostfxr.dll','e_sqlite3.dll','si\CODGuard LK.resources.dll','ta\CODGuard LK.resources.dll')) {
        if (-not (Test-Path -LiteralPath (Join-Path $publish $required))) { throw "Publish omitted $required." }
    }
    if (Get-ChildItem -LiteralPath $publish -Recurse -Filter '*LicenseGenerator*') { throw 'Issuer tool is present in customer payload.' }
    Test-Payload $publish
    $noticeDir=Join-Path $publish 'ThirdPartyNotices'
    New-Item -ItemType Directory -Path $noticeDir | Out-Null
    $assets=Get-Content -LiteralPath 'CODGuard.Desktop\obj\project.assets.json' -Raw | ConvertFrom-Json
    $packageNames=@($assets.libraries.PSObject.Properties | Where-Object {$_.Value.type -eq 'package'} | ForEach-Object {$_.Name})
    $packageNames += @("Microsoft.NETCore.App.Runtime.win-x64/$runtime","Microsoft.WindowsDesktop.App.Runtime.win-x64/$runtime")
    foreach($package in $packageNames | Sort-Object -Unique) {
        $relative=$package.ToLowerInvariant().Replace('/','\')
        $folder=$assets.packageFolders.PSObject.Properties.Name | ForEach-Object {Join-Path $_ $relative} | Where-Object {Test-Path -LiteralPath $_} | Select-Object -First 1
        if(-not $folder){continue}
        $target=Join-Path $noticeDir ($package.Replace('/','-'))
        New-Item -ItemType Directory -Path $target | Out-Null
        Get-ChildItem -LiteralPath $folder -File | Where-Object {$_.Name -match '(?i)license|notice|\.nuspec$'} | Copy-Item -Destination $target
    }
    if(-not $PortableOnly){
        $innoLicense=Join-Path (Split-Path -Parent $InnoCompiler) 'license.txt'
        if(Test-Path -LiteralPath $innoLicense){Copy-Item -LiteralPath $innoLicense -Destination (Join-Path $noticeDir 'InnoSetup-LICENSE.txt')}
    }
    Sign-Artifact (Join-Path $publish 'CODGuard LK.exe')

    $installer = Join-Path $output 'Installer'
    $portable = Join-Path $output 'Portable'
    $userDocs = Join-Path $output 'User_Documentation'
    $releaseDocs = Join-Path $output 'Release_Notes'
    $devDocs = Join-Path $output 'Developer_Documentation'
    New-Item -ItemType Directory -Path $installer,$portable,$userDocs,$releaseDocs,$devDocs | Out-Null
    if ($PublicKey) { Copy-Item -LiteralPath $keyPath -Destination $devDocs }
    foreach($file in @('README.md','INSTALLATION_GUIDE.md','THIRD_PARTY_LICENSES.md','SOFTWARE_LICENSE_DRAFT.md','PRIVACY_NOTICE_DRAFT.md')) {
        Copy-Item -LiteralPath $file -Destination $userDocs
    }
    Copy-Item -LiteralPath 'THIRD_PARTY_LICENSES.md' -Destination $publish
    foreach($file in @('RELEASE_NOTES.md','CHANGELOG.md','KNOWN_LIMITATIONS.md','DEVELOPMENT_PROGRESS.md','TESTING.md','PRODUCT_DESCRIPTION.md')) {
        Copy-Item -LiteralPath $file -Destination $releaseDocs
    }
    foreach($file in @('COMMERCIAL_OPERATIONS.md','DEVICE_APPROVAL_AND_UPDATES.md','OWNER_PORTAL_DEPLOYMENT.md','ARCHITECTURE.md','DATABASE_SCHEMA.md','FINANCIAL_MODEL.md','ReleaseTools\REPRODUCIBLE_BUILD.md')) {
        Copy-Item -LiteralPath $file -Destination $devDocs
    }
    $python = (Get-Command python.exe -ErrorAction Stop).Source
    Run-Tool $python @('ReleaseTools\BuildManuals.py',$userDocs,$version)
    if (-not $PortableOnly) {
        Run-Tool $InnoCompiler @('/Qp',"/DPublisher=$Publisher","/DReleaseVersion=$version","/DPublishDir=$publish","/DInstallerDir=$installer",("/DProductIcon="+(Join-Path $project 'CODGuard.Desktop\CODGuard.ico')),'ReleaseTools\CODGuard.iss')
        $setup = Join-Path $installer "CODGuard_LK_Setup_v$version.exe"
        if (-not (Test-Path -LiteralPath $setup)) { throw 'Installer compiler did not create the expected EXE.' }
        Sign-Artifact $setup
    }
    [IO.Compression.ZipFile]::CreateFromDirectory($publish,(Join-Path $portable "CODGuard_LK_Portable_v$version.zip"),'Optimal',$false)

    $projects = @('CODGuard.Core','CODGuard.Application','CODGuard.Infrastructure','CODGuard.Desktop','CODGuard.Tests','CODGuard.LicenseGenerator','CODGuard.OwnerPortal','ReleaseTools')
    $extensions = @('.cs','.csproj','.xaml','.resx','.sql','.ico','.ps1','.iss','.py','.md')
    foreach ($folder in $projects) {
        foreach ($file in Get-ChildItem -LiteralPath $folder -Recurse -File) {
            $relative = $file.FullName.Substring($project.Length+1)
            if ($relative -match '[\\/](bin|obj|__pycache__)[\\/]' -or $file.Extension -notin $extensions) { continue }
            $target = Join-Path $source $relative
            New-Item -ItemType Directory -Path (Split-Path $target) -Force | Out-Null
            Copy-Item -LiteralPath $file.FullName -Destination $target
        }
    }
    Get-ChildItem -File | Where-Object { $_.Extension -eq '.md' -or $_.Name -in 'CODGuard.slnx','Directory.Build.props','global.json','.gitignore' } |
        Copy-Item -Destination $source
    Test-Payload $source
    [IO.Compression.ZipFile]::CreateFromDirectory($source,(Join-Path $output "CODGuard_LK_Source_v$version.zip"),'Optimal',$false)

    @("Version: $version","Runtime: $runtime","Publisher: $Publisher","Issuer public key provisioned: $([bool]$PublicKey)","Portal public key provisioned: $([bool]$PortalPublicKey)","Authenticode requested and verified: $([bool]$SigningThumbprint)") |
        Set-Content -LiteralPath (Join-Path $output 'Build_Configuration.txt') -Encoding UTF8
    $checksums = Get-ChildItem -LiteralPath $output -Recurse -File | Sort-Object FullName | ForEach-Object {
        '{0}  {1}' -f (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant(),$_.FullName.Substring($output.Length+1).Replace('\','/')
    }
    $checksums | Set-Content -LiteralPath (Join-Path $output 'SHA256SUMS.txt') -Encoding ASCII
    Write-Output "Release files: $output"
}
finally {
    Pop-Location
    $resolved = (Resolve-Path -LiteralPath $stage).Path
    $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
    if ($resolved.StartsWith($tempRoot,[StringComparison]::OrdinalIgnoreCase) -and (Split-Path -Leaf $resolved) -match '^CODGuardBuild-[a-f0-9]{32}$') {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
