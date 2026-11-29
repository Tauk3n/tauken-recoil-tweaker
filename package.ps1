<#
.SYNOPSIS
    Packs a ready-to-install zip from the built DLLs and the files in packaging/.

.DESCRIPTION
    Run build.ps1 first (or pass -SkipBuild to reuse existing artifacts).
    The archive keeps forward slashes so it unpacks correctly on any OS.

.EXAMPLE
    .\package.ps1

.EXAMPLE
    .\package.ps1 -Version 1.0.0 -SkipBuild
#>
[CmdletBinding()]
param(
    [string]$Version = '1.0.0',
    [switch]$SkipBuild,
    [string]$SPTDir
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

if (-not $SkipBuild) {
    & (Join-Path $root 'build.ps1') -SPTDir $SPTDir
    if ($LASTEXITCODE -ne 0) { throw 'build.ps1 failed' }
}

$stage = Join-Path $root 'dist\stage'
$clientDir = Join-Path $stage 'BepInEx\plugins\TaukenRecoilTweakerClient'
$serverDir = Join-Path $stage 'SPT_Runtime\user\mods\TaukenRecoilTweaker'

if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Force $clientDir, $serverDir | Out-Null

Copy-Item (Join-Path $root 'README.md') (Join-Path $clientDir 'README.md') -Force
Copy-Item (Join-Path $root 'README.md') (Join-Path $serverDir 'README.md') -Force
Copy-Item (Join-Path $root 'LICENSE') (Join-Path $serverDir 'LICENSE') -Force
Copy-Item (Join-Path $root 'docs\DEFAULT-SETTINGS.md') (Join-Path $serverDir 'DEFAULT-SETTINGS.md') -Force
Copy-Item (Join-Path $root 'packaging\INSTALL.txt') (Join-Path $stage 'INSTALL.txt') -Force
Copy-Item (Join-Path $root 'packaging\config.jsonc') (Join-Path $serverDir 'config.jsonc') -Force
Copy-Item (Join-Path $root 'packaging\package.json') (Join-Path $serverDir 'package.json') -Force
Copy-Item (Join-Path $root 'artifacts\RecoilTweaker.dll') (Join-Path $serverDir 'RecoilTweaker.dll') -Force
Copy-Item (Join-Path $root 'artifacts\RecoilTweakerClient.dll') (Join-Path $clientDir 'RecoilTweakerClient.dll') -Force

$zip = Join-Path $root "dist\TaukenRecoilTweaker-$Version.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$archive = [System.IO.Compression.ZipFile]::Open($zip, [System.IO.Compression.ZipArchiveMode]::Create)
try {
    Get-ChildItem $stage -Recurse -File | ForEach-Object {
        $rel = $_.FullName.Substring($stage.Length + 1).Replace('\', '/')
        $entry = $archive.CreateEntry($rel, [System.IO.Compression.CompressionLevel]::Optimal)
        $stream = $entry.Open()
        try {
            $bytes = [System.IO.File]::ReadAllBytes($_.FullName)
            $stream.Write($bytes, 0, $bytes.Length)
        }
        finally { $stream.Dispose() }
        '{0}  {1} bytes' -f $rel, $_.Length
    }
}
finally { $archive.Dispose() }

$info = Get-Item $zip
'{0}  {1} bytes  sha256 {2}' -f $info.Name, $info.Length, (Get-FileHash $zip -Algorithm SHA256).Hash
