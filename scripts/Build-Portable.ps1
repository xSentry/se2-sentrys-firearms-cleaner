#Requires -Version 7.0
[CmdletBinding()]
param(
    [string]$GameDirectory = $env:SE2_GAME_DIR,
    [version]$Version = '0.2.0.0',
    [string]$RuntimeVersion = '10.0.16'
)

$ErrorActionPreference = 'Stop'
if ($Version.Build -lt 0 -or $Version.Revision -lt 0) { throw 'Use a version with four components.' }
if (-not $GameDirectory -or -not (Test-Path -LiteralPath (Join-Path $GameDirectory 'VRage.Library.dll') -PathType Leaf)) {
    throw 'Set SE2_GAME_DIR or pass -GameDirectory with the installed Space Engineers 2 Game2 folder.'
}
$gamePath = (Resolve-Path -LiteralPath $GameDirectory).Path
$gameBuild = (Get-Item -LiteralPath (Join-Path $gamePath 'SpaceEngineers2.exe')).VersionInfo.FileVersion
if ($gameBuild -notin '4.1.1.90', '4.1.1.97') {
    Write-Warning "Reference build $gameBuild has not been tested. Tested builds 4.1.1.90 and 4.1.1.97."
}

$repository = Split-Path -Parent $PSScriptRoot
$artifacts = Join-Path $repository 'artifacts'
$buildRoot = Join-Path $artifacts ('stage-' + [guid]::NewGuid().ToString('N'))
$stage = Join-Path $buildRoot 'SentrysFirearmsCleaner'
$buildPath = Join-Path $buildRoot 'dotnet'
New-Item -ItemType Directory -Path $stage | Out-Null

try {
    $project = Join-Path $repository 'src\Cleaner.Desktop\Cleaner.Desktop.csproj'
    dotnet publish $project -c Release -r win-x64 --self-contained true -o $stage --artifacts-path $buildPath `
        "-p:SE2_GAME_DIR=$gamePath" "-p:Version=$($Version.ToString(3))" "-p:RuntimeFrameworkVersion=$RuntimeVersion" `
        -p:DebugType=none -p:DebugSymbols=false
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE." }
    if (Get-ChildItem -LiteralPath $stage -Recurse -File | Where-Object Name -Match '^(VRage|Game2|SpaceEngineers2)') {
        throw 'Game assemblies must not be included in the cleaner package.'
    }

    $licenses = Join-Path $stage 'Licenses'
    New-Item -ItemType Directory -Path $licenses | Out-Null
    $restore = Get-Content -LiteralPath (Join-Path $buildPath 'obj\Cleaner.Desktop\project.assets.json') -Raw | ConvertFrom-Json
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
    Copy-Item -LiteralPath (Join-Path $repository 'packaging\Portable-Readme.txt') -Destination (Join-Path $stage 'Readme.txt')

    $archiveName = "SentrysFirearmsCleaner-$($Version.ToString(4))-portable-x64.zip"
    $archive = Join-Path $artifacts $archiveName
    $candidate = Join-Path $buildRoot 'candidate.zip'
    [System.IO.Compression.ZipFile]::CreateFromDirectory($stage, $candidate, [System.IO.Compression.CompressionLevel]::Optimal, $true)
    (Get-FileHash -LiteralPath $candidate -Algorithm SHA256).Hash.ToLowerInvariant() + '  ' + $archiveName |
        Set-Content -LiteralPath "$candidate.sha256" -Encoding ascii
    Move-Item -LiteralPath $candidate -Destination $archive -Force
    Move-Item -LiteralPath "$candidate.sha256" -Destination "$archive.sha256" -Force
    Write-Output "Built portable ZIP: $archive"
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
