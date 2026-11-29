<#
.SYNOPSIS
    Packs a ready-to-install zip from the built DLL and the files in packaging/.

.DESCRIPTION
    Run build.ps1 first (or pass -SkipBuild to reuse an existing artifact).
    Layout inside the archive:
        INSTALL.txt
        LICENSE
        BepInEx/plugins/RecoilTweaker/RecoilTweaker.dll
        BepInEx/plugins/RecoilTweaker/README.md
    The archive keeps forward slashes so it unpacks correctly on any OS.

.EXAMPLE
    .\package.ps1 -Version 2.0.0

.EXAMPLE
    .\package.ps1 -Version 2.0.0 -SkipBuild
#>
[CmdletBinding()]
param(
    [string]$Version = '2.0.0',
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
$modDir = Join-Path $stage 'BepInEx\plugins\RecoilTweaker'

if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Force $modDir | Out-Null

Copy-Item (Join-Path $root 'README.md') (Join-Path $modDir 'README.md') -Force
Copy-Item (Join-Path $root 'LICENSE') (Join-Path $stage 'LICENSE') -Force
Copy-Item (Join-Path $root 'packaging\INSTALL.txt') (Join-Path $stage 'INSTALL.txt') -Force
Copy-Item (Join-Path $root 'artifacts\RecoilTweaker.dll') (Join-Path $modDir 'RecoilTweaker.dll') -Force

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
