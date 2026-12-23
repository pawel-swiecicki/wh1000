# Publikuje aplikację (self-contained, win-x64) i buduje z niej instalator.
# Wymaga .NET 10 SDK i Inno Setup 6. Wersja pochodzi z ostatniego tagu gita (np. v1.1.1).
param(
    [string]$Version
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent

if (-not $Version) {
    $tag = git -C $root describe --tags --abbrev=0 2>$null
    $Version = if ($tag) { $tag.TrimStart('v') } else { '0.0.0' }
}

$iscc = @(
    (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
) | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
if (-not $iscc) { throw 'Nie znaleziono Inno Setup 6 (ISCC.exe). Zainstaluj: winget install JRSoftware.InnoSetup' }

$publish = Join-Path $root 'dist'
if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }

dotnet publish (Join-Path $root 'src\Wh1000.Tray') -c Release -r win-x64 --self-contained `
    -p:Version=$Version -o $publish
if ($LASTEXITCODE) { throw "dotnet publish zakończył się kodem $LASTEXITCODE" }

& $iscc "/DAppVersion=$Version" "/DSourceDir=$publish" (Join-Path $PSScriptRoot 'Wh1000.iss')
if ($LASTEXITCODE) { throw "ISCC zakończył się kodem $LASTEXITCODE" }

Get-Item (Join-Path $root "dist-installer\Wh1000-$Version-setup.exe")
