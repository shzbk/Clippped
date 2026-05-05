# One-shot build script: produces ClipppedSetup-<version>.exe
#
# Prerequisites (one-time):
#   - .NET 8 SDK (build only — runtime is .NET Framework 4.8, preinstalled on Windows)
#   - Inno Setup 6  (winget install JRSoftware.InnoSetup)
#
# Run from repo root:
#   powershell -File .\installer\build-installer.ps1

$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
Push-Location $repoRoot
try {
    Write-Host "==> Building Clippped (Release, net48)..." -ForegroundColor Cyan
    & dotnet build .\Clippped\Clippped.csproj -c Release --nologo
    if ($LASTEXITCODE -ne 0) { throw "dotnet build failed (exit $LASTEXITCODE)" }

    $buildDir = Join-Path $repoRoot 'Clippped\bin\Release\net48'
    $exe = Join-Path $buildDir 'Clippped.exe'
    if (-not (Test-Path $exe)) { throw "Built EXE not found at $exe" }
    $size = (Get-Item $exe).Length
    Write-Host "    Built Clippped.exe ($([Math]::Round($size/1KB,1)) KB)"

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
        Write-Host "    Size: $([Math]::Round($output.Length/1KB,1)) KB"
    }
}
finally {
    Pop-Location
}
