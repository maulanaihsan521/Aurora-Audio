param(
    [string]$BuildDir = ""
)

# Menjalankan seluruh suite tes native (dsp, device, apo) dari hasil scripts\build_native.ps1.
# Exit code 0 hanya jika ketiga suite lulus (0 failures).
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

if (-not $BuildDir) { $BuildDir = Join-Path $root "artifacts\build\native" }
$testsDir = Join-Path $BuildDir "tests"
$nativeDir = Join-Path $root "artifacts\native\win-x64"
if (-not (Test-Path -LiteralPath $nativeDir)) {
    throw "Folder native tidak ditemukan: $nativeDir. Jalankan scripts\build_native.cmd lebih dulu."
}
$nativeDll = Join-Path $nativeDir "AuroraAudioNative.dll"
$apoDll = Join-Path $nativeDir "AuroraAudioAPO.dll"

$cases = @(
    @{ Name = "dsp_tests.exe"; Args = @() },
    @{ Name = "device_tests.exe"; Args = @($nativeDll) },
    @{ Name = "apo_tests.exe"; Args = @($apoDll) }
)

$failed = 0
foreach ($case in $cases) {
    $exe = Join-Path $testsDir $case.Name
    if (-not (Test-Path -LiteralPath $exe)) {
        throw "Tes native tidak ditemukan: $exe. Jalankan scripts\build_native.cmd lebih dulu."
    }
    foreach ($arg in $case.Args) {
        if (-not (Test-Path -LiteralPath $arg)) { throw "DLL native tidak ditemukan: $arg" }
    }
    Write-Host "== $($case.Name) =="
    Push-Location $nativeDir
    try {
        $output = & $exe @($case.Args) 2>&1
        $code = $LASTEXITCODE
    } finally {
        Pop-Location
    }
    $output | ForEach-Object { Write-Host ([string]$_) }
    if ($code -ne 0) {
        $failed++
        Write-Host "GAGAL: $($case.Name) exit=$code"
    } else {
        Write-Host "OK: $($case.Name) exit=0"
    }
}

if ($failed -gt 0) {
    throw "$failed suite tes native gagal."
}
Write-Host "Semua tes native lulus."
exit 0
