#Requires -Version 7.0
[CmdletBinding()]
param(
    [string]$GameDirectory = $env:SE2_GAME_DIR,
    [string]$IdentityName = 'SentrysFirearms.SaveCleaner',
    [string]$Publisher = 'CN=SentrysFirearms',
    [string]$PublisherDisplayName = "Sentry's Firearms",
    [version]$Version = '0.1.0.0',
    [string]$RuntimeVersion = '10.0.16',
    [string]$MakeAppxPath
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$repository = Split-Path -Parent $PSScriptRoot

if (-not $GameDirectory -or -not (Test-Path -LiteralPath (Join-Path $GameDirectory 'VRage.Library.dll') -PathType Leaf)) {
    throw 'Set SE2_GAME_DIR or pass -GameDirectory with the installed Space Engineers 2 Game2 folder.'
}
$gamePath = (Resolve-Path -LiteralPath $GameDirectory).Path
if ((Get-Item -LiteralPath (Join-Path $gamePath 'SpaceEngineers2.exe')).VersionInfo.FileVersion -ne '4.1.1.90') {
    throw 'Packaging requires the Space Engineers 2 4.1.1.90 reference installation.'
}
if (-not $MakeAppxPath) {
    $kits = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Windows Kits\10\bin'
    $MakeAppxPath = Get-ChildItem -LiteralPath $kits -Directory |
        Sort-Object Name -Descending |
        ForEach-Object { Join-Path $_.FullName 'x64\makeappx.exe' } |
        Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
}
if (-not $MakeAppxPath) { throw 'Install the Windows SDK or pass its x64 makeappx.exe path.' }
if ($Version.Build -lt 0 -or $Version.Revision -lt 0) { throw 'Use an MSIX version with four components.' }

$artifacts = Join-Path $repository 'artifacts'
$buildRoot = Join-Path $artifacts ('stage-' + [guid]::NewGuid().ToString('N'))
$stage = Join-Path $buildRoot 'package'
New-Item -ItemType Directory -Path $stage | Out-Null

try {
    $project = Join-Path $repository 'src\Cleaner.Desktop\Cleaner.Desktop.csproj'
    dotnet publish $project -c Release -r win-x64 --self-contained true -o $stage "-p:SE2_GAME_DIR=$gamePath" `
        "-p:Version=$($Version.ToString(3))" "-p:RuntimeFrameworkVersion=$RuntimeVersion" -p:DebugType=none -p:DebugSymbols=false
    if (Get-ChildItem -LiteralPath $stage -File | Where-Object Name -Match '^(VRage|Game2|SpaceEngineers2)') {
        throw 'Game assemblies must not be included in the cleaner package.'
    }

    $assets = Join-Path $stage 'Assets'
    New-Item -ItemType Directory -Path $assets | Out-Null
    Get-ChildItem -LiteralPath (Join-Path $repository 'packaging\Assets') -Filter '*.png' -File | ForEach-Object {
        Copy-Item -LiteralPath $_.FullName -Destination $assets
    }
    $licenses = Join-Path $stage 'Licenses'
    New-Item -ItemType Directory -Path $licenses | Out-Null
    $restore = Get-Content -LiteralPath (Join-Path (Split-Path -Parent $project) 'obj\project.assets.json') -Raw | ConvertFrom-Json
    $packages = $restore.project.restore.packagesPath
    $dependencies = [ordered]@{
        'DotNet' = "microsoft.netcore.app.runtime.win-x64\$RuntimeVersion"
        'WPF' = "microsoft.windowsdesktop.app.runtime.win-x64\$RuntimeVersion"
        'System.IO.Hashing' = 'system.io.hashing\9.0.10'
    }
    foreach ($dependency in $dependencies.GetEnumerator()) {
        Get-ChildItem -LiteralPath (Join-Path $packages $dependency.Value) -File | Where-Object Name -Match '^(license|third-party-notices)' | ForEach-Object {
            Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $licenses "$($dependency.Key)-$($_.Name)")
        }
    }
    [xml]$manifest = Get-Content -LiteralPath (Join-Path $repository 'packaging\AppxManifest.xml') -Raw
    $manifest.Package.Identity.Name = $IdentityName
    $manifest.Package.Identity.Publisher = $Publisher
    $manifest.Package.Identity.Version = $Version.ToString(4)
    $manifest.Package.Properties.PublisherDisplayName = $PublisherDisplayName
    $manifest.Save((Join-Path $stage 'AppxManifest.xml'))
    $package = Join-Path $artifacts "SentrysFirearmsCleaner-$($Version.ToString(4))-x64.msix"
    $candidate = Join-Path $buildRoot 'candidate.msix'
    $packLog = Join-Path $artifacts 'makeappx-pack.log'
    $unpackLog = Join-Path $artifacts 'makeappx-unpack.log'
    try { & $MakeAppxPath pack /d $stage /p $candidate *> $packLog }
    catch { Get-Content -LiteralPath $packLog -Tail 15; throw }
    try { & $MakeAppxPath unpack /p $candidate /d (Join-Path $buildRoot 'verify') *> $unpackLog }
    catch { Get-Content -LiteralPath $unpackLog -Tail 15; throw }
    Move-Item -LiteralPath $candidate -Destination $package -Force
    (Get-FileHash -LiteralPath $package -Algorithm SHA256).Hash.ToLowerInvariant() + '  ' + (Split-Path -Leaf $package) |
        Set-Content -LiteralPath "$package.sha256" -Encoding ascii
    Write-Output "Verified package: $package"
}
finally {
    $actual = (Resolve-Path -LiteralPath $buildRoot).Path
    $artifactRoot = (Resolve-Path -LiteralPath $artifacts).Path
    if (-not ([string]::Equals((Split-Path -Parent $actual), $artifactRoot, [StringComparison]::OrdinalIgnoreCase)) -or
        (Split-Path -Leaf $actual) -notmatch '^stage-[a-f0-9]{32}$') {
        throw 'Could not verify the package staging path.'
    }
    Remove-Item -LiteralPath $actual -Recurse -Force
}
