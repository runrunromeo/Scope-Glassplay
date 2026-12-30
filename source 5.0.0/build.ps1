# Builds ScopeGlassplay.dll for SPT 5.0 from this folder.
#   ./build.ps1
# Needs the .NET 10 SDK and, the first time, the internet: the reference packages come from the feeds in NuGet.Config.
# Output: bin\Release\ScopeGlassplay.dll
[CmdletBinding()]
param([string]$DotNetPath = 'dotnet')
$ErrorActionPreference = 'Stop'
& $DotNetPath build (Join-Path $PSScriptRoot 'ScopeGlassplay.csproj') -c Release --nologo
if ($LASTEXITCODE -ne 0) { throw "Build failed with exit code $LASTEXITCODE." }
Write-Output (Join-Path $PSScriptRoot 'bin\Release\ScopeGlassplay.dll')
