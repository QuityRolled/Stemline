# Builds a self-contained Stemline Windows installer:
# setup exe + ZIP payload + "SLSETUP1" footer (8-byte magic + u64 little-endian payload length).
# © 2027-2028 QuityRolled
param(
    [Parameter(Mandatory = $true)][string]$PayloadZip,
    [Parameter(Mandatory = $true)][string]$SetupExe,
    [string]$Output = "dist/stemline-setup.exe"
)

$ErrorActionPreference = "Stop"

$setupPath = (Resolve-Path $SetupExe).Path
$payloadPath = (Resolve-Path $PayloadZip).Path
$outFull = [IO.Path]::GetFullPath($Output)
$outDir = [IO.Path]::GetDirectoryName($outFull)
if ($outDir) { [IO.Directory]::CreateDirectory($outDir) | Out-Null }

$setupBytes = [IO.File]::ReadAllBytes($setupPath)
$payloadBytes = [IO.File]::ReadAllBytes($payloadPath)

$stream = [IO.File]::Open($outFull, [IO.FileMode]::Create, [IO.FileAccess]::Write)
try {
    $stream.Write($setupBytes, 0, $setupBytes.Length)
    $stream.Write($payloadBytes, 0, $payloadBytes.Length)
    $magic = [Text.Encoding]::ASCII.GetBytes("SLSETUP1")
    $stream.Write($magic, 0, $magic.Length)
    $length = [BitConverter]::GetBytes([UInt64]$payloadBytes.Length)
    $stream.Write($length, 0, $length.Length)
}
finally {
    $stream.Close()
}

$written = (Get-Item $outFull).Length
if ($written -ne ($setupBytes.Length + $payloadBytes.Length + 16)) {
    throw "Installer size mismatch: wrote $written bytes."
}
Write-Host "Built $outFull ($written bytes, payload $($payloadBytes.Length) bytes)"
