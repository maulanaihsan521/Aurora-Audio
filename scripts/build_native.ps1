param(
    [string]$Configuration = "Release",
    [switch]$Clean
)

# Build native C++20 modules (DSP, analyzer, loopback engine, device detection,
# native bridge, APO + native tests) with MSVC + CMake + Ninja.
#
# Portable: Visual Studio / Build Tools 2022 ditemukan lewat vswhere (semua produk),
# lalu CMake + Ninja diambil dari instalasi VS atau dari PATH. Override opsional:
#   AURORA_VS_DIR, AURORA_CMAKE, AURORA_NINJA
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

function Resolve-ExistingPath([string]$explicit, [string]$commandName, [string[]]$candidates) {
    if ($explicit -and (Test-Path -LiteralPath $explicit)) { return (Resolve-Path -LiteralPath $explicit).Path }
    foreach ($c in $candidates) {
        if ($c -and (Test-Path -LiteralPath $c)) { return $c }
    }
    $cmd = Get-Command $commandName -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($cmd -and $cmd.Source) { return $cmd.Source }
    return $null
}

$vsCandidates = New-Object System.Collections.Generic.List[string]
if ($env:AURORA_VS_DIR) { $vsCandidates.Add($env:AURORA_VS_DIR) }

$pf86 = [Environment]::GetEnvironmentVariable("ProgramFiles(x86)")
if ($pf86) {
    $vswhere = Join-Path $pf86 "Microsoft Visual Studio\Installer\vswhere.exe"
    if (Test-Path -LiteralPath $vswhere) {
        try {
            $json = & $vswhere -products * -all -prerelease -format json 2>$null | Out-String
            if ($json -and $json.Trim().Length -gt 2) {
                foreach ($inst in @($json | ConvertFrom-Json)) {
                    if ($inst.installationPath) { $vsCandidates.Add([string]$inst.installationPath) }
                }
            }
        } catch {
            Write-Host "[build_native] vswhere gagal dibaca, memakai kandidat path standar..."
        }
    }
    foreach ($edition in @("BuildTools", "Community", "Professional", "Enterprise")) {
        $vsCandidates.Add((Join-Path $pf86 "Microsoft Visual Studio\2022\$edition"))
    }
    $vsCandidates.Add((Join-Path $pf86 "Microsoft Visual Studio\2019\BuildTools"))
    $vsCandidates.Add((Join-Path $pf86 "Microsoft Visual Studio\2019\Community"))
}
if ($env:ProgramFiles) {
    foreach ($edition in @("Community", "Professional", "Enterprise", "BuildTools")) {
        $vsCandidates.Add((Join-Path $env:ProgramFiles "Microsoft Visual Studio\2022\$edition"))
    }
}

$vs = $null
foreach ($c in $vsCandidates) {
    if ($c -and (Test-Path -LiteralPath (Join-Path $c "VC\Auxiliary\Build\vcvars64.bat"))) {
        $vs = $c
        break
    }
}
if (-not $vs) {
    throw "Visual Studio / Build Tools dengan C++ workload (vcvars64.bat) tidak ditemukan. Pasang 'Desktop development with C++' atau atur AURORA_VS_DIR."
}

$vsCmake = Join-Path $vs "Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe"
$vsNinja = Join-Path $vs "Common7\IDE\CommonExtensions\Microsoft\CMake\Ninja\ninja.exe"
$cmake = Resolve-ExistingPath $env:AURORA_CMAKE "cmake.exe" @($vsCmake)
$ninja = Resolve-ExistingPath $env:AURORA_NINJA "ninja.exe" @($vsNinja)
if (-not $cmake) { throw "CMake tidak ditemukan (tidak ada di instalasi VS maupun PATH). Atur AURORA_CMAKE." }
if (-not $ninja) { throw "Ninja tidak ditemukan (tidak ada di instalasi VS maupun PATH). Atur AURORA_NINJA." }

$nativeSrc = Join-Path $root "src\native"
$buildDir = Join-Path $root "artifacts\build\native"
if ($Clean -and (Test-Path -LiteralPath $buildDir)) {
    Remove-Item -LiteralPath $buildDir -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $buildDir | Out-Null

Write-Host "[build_native] Visual Studio : $vs"
Write-Host "[build_native] CMake         : $cmake"
Write-Host "[build_native] Ninja         : $ninja"
Write-Host "[build_native] Build         : $Configuration -> $buildDir"

$vcvars = Join-Path $vs "VC\Auxiliary\Build\vcvars64.bat"
$cmdFile = Join-Path $env:TEMP ("aurora_build_native_" + [Guid]::NewGuid().ToString("N") + ".cmd")
$lines = @(
    "@echo off",
    "call `"$vcvars`" >nul",
    "if errorlevel 1 exit /b 1",
    "`"$cmake`" -S `"$nativeSrc`" -B `"$buildDir`" -G Ninja -DCMAKE_BUILD_TYPE=$Configuration -DCMAKE_MAKE_PROGRAM=`"$ninja`" -DCMAKE_C_COMPILER=cl -DCMAKE_CXX_COMPILER=cl -DAURORA_BUILD_TESTS=ON",
    "if errorlevel 1 exit /b 1",
    "`"$cmake`" --build `"$buildDir`" --config $Configuration",
    "exit /b %errorlevel%"
)
Set-Content -LiteralPath $cmdFile -Value $lines -Encoding ASCII
$code = 1
try {
    & cmd.exe /d /c "`"$cmdFile`""
    $code = $LASTEXITCODE
} finally {
    Remove-Item -LiteralPath $cmdFile -Force -ErrorAction SilentlyContinue
}
if ($code -ne 0) {
    throw "Build native gagal (exit $code)."
}

$nativeOut = Join-Path $root "artifacts\native\win-x64"
New-Item -ItemType Directory -Force -Path $nativeOut | Out-Null
$dlls = @(
    @{ Name = "AuroraAudioNative.dll"; Source = (Join-Path $buildDir "AuroraAudio.NativeBridge\AuroraAudioNative.dll") },
    @{ Name = "AuroraAudioAPO.dll"; Source = (Join-Path $buildDir "AuroraAudio.APO\AuroraAudioAPO.dll") }
)
foreach ($dll in $dlls) {
    if (-not (Test-Path -LiteralPath $dll.Source)) { throw "Output native tidak ditemukan: $($dll.Source)" }
    Copy-Item -LiteralPath $dll.Source -Destination (Join-Path $nativeOut $dll.Name) -Force
}
if (-not (Test-Path -LiteralPath (Join-Path $buildDir "tests\dsp_tests.exe"))) {
    throw "Tes native tidak dibangun: $buildDir\tests\dsp_tests.exe"
}

Write-Host "[build_native] OK: AuroraAudioNative.dll + AuroraAudioAPO.dll -> $nativeOut"
Write-Host "[build_native] Tes native -> $(Join-Path $buildDir 'tests') (jalankan scripts\test_native.ps1)"
exit 0
