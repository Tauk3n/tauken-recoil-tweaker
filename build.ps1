<#
.SYNOPSIS
    Builds Tauken's Recoil Tweaker (client-only BepInEx plugin).

.DESCRIPTION
    Requires the .NET 10 SDK and a local SPT 5.0 install launched at least once
    (BepInEx\interop and BepInEx\plugins\sptushonka are the references). The SPT folder
    is taken from -SPTDir, else from the SPT_DIR environment variable, else from the
    fallback in Directory.Build.props.

.EXAMPLE
    .\build.ps1 -SPTDir D:\SPT

.EXAMPLE
    $env:SPT_DIR = 'D:\SPT'; .\build.ps1
#>
[CmdletBinding()]
param(
    [string]$SPTDir,
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

if ($SPTDir) { $env:SPT_DIR = (Resolve-Path $SPTDir).Path }

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw "dotnet SDK not found in PATH. Install the .NET SDK: https://dotnet.microsoft.com/download"
}

Write-Host "SPT folder: $(if ($env:SPT_DIR) { $env:SPT_DIR } else { '(fallback from Directory.Build.props)' })"

$project = Join-Path $root 'src\RecoilTweaker\RecoilTweaker.csproj'
$outDir = Join-Path $root 'artifacts'

Write-Host "Building $project ..."
& dotnet build $project -c $Configuration -v q -nologo
if ($LASTEXITCODE -ne 0) { throw "Build failed: $project" }

# The csproj writes straight into artifacts/ (OutputPath), so there is nothing to copy here.
$dll = Join-Path $outDir 'RecoilTweaker.dll'
if (-not (Test-Path $dll)) { throw "Build produced no DLL at $dll" }

Get-ChildItem $outDir -Filter *.dll | ForEach-Object {
    '{0}  {1} bytes  {2}' -f $_.Name, $_.Length, (Get-FileHash $_.FullName -Algorithm SHA256).Hash
}

Write-Host "Done. DLL is in $outDir"
