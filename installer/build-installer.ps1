# One-shot build script: produces ClipppedSetup-<version>.exe
#
# Prerequisites (one-time):
#   - .NET 8 SDK
#   - Inno Setup 6  (winget install JRSoftware.InnoSetup)
#
# Run from repo root:
#   powershell -File .\installer\build-installer.ps1

$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
Push-Location $repoRoot
try {
    Write-Host "==> Publishing self-contained build..." -ForegroundColor Cyan
    & dotnet publish .\Clippped\Clippped.csproj -p:PublishProfile=win-x64 -c Release --nologo
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed (exit $LASTEXITCODE)" }

    $publishDir = Join-Path $repoRoot 'Clippped\bin\Release\net8.0-windows\win-x64\publish'
    $exe = Join-Path $publishDir 'Clippped.exe'
    if (-not (Test-Path $exe)) { throw "Published EXE not found at $exe" }
    $size = (Get-Item $exe).Length
    Write-Host "    Published Clippped.exe ($([Math]::Round($size/1MB,1)) MB)"

    $iscc = $null
    foreach ($p in @(
        "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
        "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
    )) {
        if (Test-Path $p) { $iscc = $p; break }
    }
    if (-not $iscc) {
        throw "Inno Setup 6 not found. Install with:`n    winget install JRSoftware.InnoSetup"
    }

    Write-Host "==> Compiling installer with Inno Setup..." -ForegroundColor Cyan
    & $iscc (Join-Path $repoRoot 'installer\Clippped.iss')
    if ($LASTEXITCODE -ne 0) { throw "Inno Setup compile failed (exit $LASTEXITCODE)" }

    $output = Get-ChildItem (Join-Path $repoRoot 'installer\Output') -Filter 'ClipppedSetup-*.exe' |
        Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if ($output) {
        Write-Host ""
        Write-Host "[OK] Installer ready: $($output.FullName)" -ForegroundColor Green
        Write-Host "    Size: $([Math]::Round($output.Length/1MB,1)) MB"
    }
}
finally {
    Pop-Location
}
