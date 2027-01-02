# Pilgrim Cleaner - Local Release Build
# Copyright (C) 2026 Pilgrim Software
#
# Builds the same artifacts as the release workflow (.github/workflows/build-and-release.yml),
# for testing a release on your own machine. Official releases are made by pushing a tag:
#   git tag v1.2.0
#   git push origin v1.2.0
#
# Usage:  .\build-release.ps1                 (version from Directory.Build.props)
#         .\build-release.ps1 -Version 1.2.0
# Output: dist\PilgrimCleaner\                 published GUI + CLI
#         dist\PilgrimCleaner-v<ver>-Windows-x64.zip
#         dist\PilgrimCleaner-CLI-v<ver>-Windows-x64.zip  (WPF-free Server Core CLI)
#         dist\installer\PilgrimCleanerSetup.exe   (only if Inno Setup 6.3+ is installed)

[CmdletBinding()]
param (
    [string]$Version,
    # Fail instead of skipping when Inno Setup is not installed (used by CI and the release workflow).
    [switch]$RequireInstaller
)

$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"

if (-not $Version) {
    [xml]$props = Get-Content (Join-Path $PSScriptRoot "Directory.Build.props")
    $Version = $props.Project.PropertyGroup.Version
}
if ($Version -notmatch '^\d+\.\d+\.\d+$') {
    throw "Version must look like 1.2.0 (got '$Version')."
}

$DistDir = Join-Path $PSScriptRoot "dist"
$AppDir = Join-Path $DistDir "PilgrimCleaner"
$CliDir = Join-Path $DistDir "PilgrimCleaner-CLI"
$ZipFile = Join-Path $DistDir "PilgrimCleaner-v$Version-Windows-x64.zip"
$CliZipFile = Join-Path $DistDir "PilgrimCleaner-CLI-v$Version-Windows-x64.zip"

Write-Host "Packaging Pilgrim Cleaner v$Version" -ForegroundColor Cyan

if (Test-Path $DistDir) {
    Remove-Item $DistDir -Recurse -Force
}
New-Item -Path $AppDir -ItemType Directory -Force | Out-Null
New-Item -Path $CliDir -ItemType Directory -Force | Out-Null

# 1. Publish GUI and CLI (framework-dependent, sharing one folder)
foreach ($project in "PilgrimCleaner.csproj", "cli\PilgrimCli.csproj") {
    Write-Host "Publishing $project..." -ForegroundColor Gray
    & "$PSScriptRoot\dotnet.cmd" publish (Join-Path $PSScriptRoot $project) -c Release -r win-x64 --self-contained false "-p:Version=$Version" -o $AppDir --nologo
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish $project failed" }
}
Copy-Item (Join-Path $PSScriptRoot "README.md"), (Join-Path $PSScriptRoot "LICENSE") -Destination $AppDir -Force
foreach ($exe in "PilgrimCleaner.exe", "pilgrim.exe") {
    if (-not (Test-Path (Join-Path $AppDir $exe))) { throw "$exe missing from publish output" }
}

# 1b. Publish WPF-free Server Core CLI-only portable bundle (.NET 10 base Runtime only)
Write-Host "Publishing WPF-free Server Core CLI bundle..." -ForegroundColor Gray
& "$PSScriptRoot\dotnet.cmd" publish (Join-Path $PSScriptRoot "cli\PilgrimCli.csproj") -c Release -r win-x64 --self-contained false "-p:Version=$Version" -o $CliDir --nologo
if ($LASTEXITCODE -ne 0) { throw "dotnet publish cli\PilgrimCli.csproj (CLI-only) failed" }
Copy-Item (Join-Path $PSScriptRoot "README.md"), (Join-Path $PSScriptRoot "LICENSE") -Destination $CliDir -Force
foreach ($required in "pilgrim.exe", "PilgrimCleaner.Core.dll", "System.Diagnostics.EventLog.dll") {
    if (-not (Test-Path (Join-Path $CliDir $required))) { throw "$required missing from CLI-only publish output" }
}
foreach ($required in "System.Diagnostics.EventLog.dll") {
    if (-not (Test-Path (Join-Path $AppDir $required))) { throw "$required missing from combined publish output" }
}
foreach ($forbidden in "PilgrimCleaner.exe", "Wpf.Ui.dll", "PresentationFramework.dll") {
    if (Test-Path (Join-Path $CliDir $forbidden)) { throw "WPF dependency '$forbidden' leaked into CLI-only bundle!" }
}
$cliRuntimeConfig = Join-Path $CliDir "pilgrim.runtimeconfig.json"
if (-not (Test-Path $cliRuntimeConfig)) { throw "pilgrim.runtimeconfig.json missing from CLI-only publish output" }
if ((Get-Content $cliRuntimeConfig -Raw) -match 'Microsoft\.WindowsDesktop\.App') {
    throw "CLI-only pilgrim.runtimeconfig.json must NOT require Microsoft.WindowsDesktop.App!"
}
Write-Host "Smoke-testing published CLI binaries..." -ForegroundColor Gray
foreach ($dir in $CliDir, $AppDir) {
    $exe = Join-Path $dir "pilgrim.exe"
    & $exe --version
    if ($LASTEXITCODE -ne 0) { throw "Published $exe --version failed with exit code $LASTEXITCODE" }
}

# 2. Portable ZIPs (Full GUI+CLI and Server Core CLI-only)
Write-Host "Creating $ZipFile..." -ForegroundColor Gray
Compress-Archive -Path "$AppDir\*" -DestinationPath $ZipFile -CompressionLevel Optimal
Write-Host "Creating $CliZipFile..." -ForegroundColor Gray
Compress-Archive -Path "$CliDir\*" -DestinationPath $CliZipFile -CompressionLevel Optimal

# 3. Inno Setup installer (optional locally)
$iscc = Get-ChildItem "${env:ProgramFiles(x86)}\Inno Setup *\ISCC.exe", "$env:ProgramFiles\Inno Setup *\ISCC.exe" -ErrorAction SilentlyContinue |
    Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
if ($iscc) {
    Write-Host "Compiling installer with $iscc..." -ForegroundColor Gray
    & $iscc "/DMyAppVersion=$Version" (Join-Path $PSScriptRoot "installer\PilgrimCleaner.iss")
    if ($LASTEXITCODE -ne 0) { throw "ISCC failed with exit code $LASTEXITCODE" }
    if (-not (Test-Path (Join-Path $DistDir "installer\PilgrimCleanerSetup.exe"))) { throw "PilgrimCleanerSetup.exe was not created" }
} elseif ($RequireInstaller) {
    throw "Inno Setup (ISCC.exe) not found."
} else {
    Write-Host "Inno Setup not found: skipping PilgrimCleanerSetup.exe (install Inno Setup 6.3+ to build it)." -ForegroundColor Yellow
}

Write-Host "Done. Output in $DistDir" -ForegroundColor Green
