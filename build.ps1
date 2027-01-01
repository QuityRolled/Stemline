param(
    [switch]$SkipUiTests
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $root

Write-Host '== Cekirdek testleri ==' -ForegroundColor Cyan
dotnet test 'tests\MVSepZinciri.Core.Tests\MVSepZinciri.Core.Tests.csproj' -c Release --nologo
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

if (-not $SkipUiTests) {
    Write-Host '== Arayuz (bas-siz) testi ==' -ForegroundColor Cyan
    dotnet test 'tests\MVSepZinciri.UiSmokeTests\MVSepZinciri.UiSmokeTests.csproj' -c Release --nologo
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

Write-Host '== Windows tek dosya publish ==' -ForegroundColor Cyan
if (Test-Path 'dist\win-x64') { Remove-Item 'dist\win-x64' -Recurse -Force }
dotnet publish 'src\MVSepZinciri.App\MVSepZinciri.App.csproj' -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=None -p:DebugSymbols=false -o 'dist\win-x64' --nologo
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$exe = Join-Path $root 'dist\win-x64\MVSepZinciri.exe'
if (-not (Test-Path $exe)) {
    Write-Error 'MVSepZinciri.exe uretilemedi.'
    exit 1
}

$files = @(Get-ChildItem (Join-Path $root 'dist\win-x64') -File)
if ($files.Count -ne 1) {
    Write-Warning "dist\win-x64 icinde tek dosya bekleniyordu, bulunan: $($files.Count)"
}

$sizeMb = [math]::Round((Get-Item $exe).Length / 1MB, 1)
Write-Host "Hazir: $exe ($sizeMb MB)" -ForegroundColor Green
