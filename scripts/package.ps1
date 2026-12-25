param(
    [string]$Configuration = "Release",
    [string]$Runtime = "win-x64",
    [switch]$SkipZip
)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

$dotnet = Join-Path $root ".tools\dotnet\dotnet.exe"
if (-not (Test-Path $dotnet)) { throw "Local .NET SDK tidak ditemukan di $dotnet" }

$version = "1.0.0"
$release = Join-Path $root "artifacts\release"
$payload = Join-Path $release "payload"
$artifacts = Join-Path $root "artifacts"

if (Test-Path $release) { Remove-Item $release -Recurse -Force }
New-Item -ItemType Directory -Force $payload | Out-Null

Write-Host "[1/6] Publish aplikasi self-contained ($Runtime)..."
& $dotnet publish "src\desktop\AuroraAudio.App\AuroraAudio.App.csproj" `
    -c $Configuration -r $Runtime --self-contained true `
    -p:DebugType=None -p:DebugSymbols=false -o $payload --nologo -v q
if ($LASTEXITCODE -ne 0) { throw "Publish aplikasi gagal ($LASTEXITCODE)" }

Write-Host "[2/6] Menyalin dokumentasi ke payload..."
$docOut = Join-Path $payload "docs"
New-Item -ItemType Directory -Force $docOut | Out-Null
if (Test-Path "docs") { Copy-Item "docs\*.md" $docOut -Force -ErrorAction SilentlyContinue }
foreach ($doc in @("README.md", "ENVIRONMENT_REPORT.md", "PROJECT_PLAN.md", "LICENSE")) {
    if (Test-Path $doc) { Copy-Item $doc (Join-Path $payload $doc) -Force }
}

Write-Host "[3/6] Membuat arsip payload tertanam..."
$buildDir = Join-Path $artifacts "build"
New-Item -ItemType Directory -Force $buildDir | Out-Null
$embedZip = Join-Path $buildDir "AuroraAudio.Payload.zip"
if (Test-Path $embedZip) { Remove-Item $embedZip -Force }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($payload, $embedZip, [System.IO.Compression.CompressionLevel]::Optimal, $false)
if (-not (Test-Path $embedZip)) { throw "Arsip payload tertanam gagal dibuat" }
Write-Host ("      arsip payload: {0:N1} MB" -f ((Get-Item $embedZip).Length / 1MB))

Write-Host "[4/6] Publish installer single-file self-contained (payload tertanam)..."
& $dotnet publish "src\installer\AuroraAudio.Setup\AuroraAudio.Setup.csproj" `
    -c $Configuration -r $Runtime --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false `
    -p:AuroraPayloadZip="$embedZip" `
    -o $release --nologo -v q
if ($LASTEXITCODE -ne 0) { throw "Publish installer gagal ($LASTEXITCODE)" }

Write-Host "[5/6] Verifikasi payload & installer standalone..."
$required = @(
    "AuroraAudio.Setup.exe",
    "payload\AuroraAudio.exe",
    "payload\AuroraAudio.dll",
    "payload\native\win-x64\AuroraAudioNative.dll",
    "payload\native\win-x64\AuroraAudioAPO.dll"
)
foreach ($rel in $required) {
    if (-not (Test-Path (Join-Path $release $rel))) { throw "File rilis hilang: $rel" }
}
$setupPath = Join-Path $release "AuroraAudio.Setup.exe"
if ((Get-Item $setupPath).Length -lt 50MB) { throw "Installer tidak membawa payload tertanam (ukuran terlalu kecil)" }
$standalone = Join-Path $artifacts "AuroraAudio-$version-$Runtime-Setup.exe"
if (Test-Path $standalone) { Remove-Item $standalone -Force }
Copy-Item $setupPath $standalone -Force

Write-Host "[6/6] Checksum dan arsip..."
$sums = Get-ChildItem $release -Recurse -File | Where-Object { $_.Name -ne "SHA256SUMS.txt" } | Sort-Object FullName | ForEach-Object {
    $hash = (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    $rel = $_.FullName.Substring($release.Length + 1).Replace('\', '/')
    "$hash  $rel"
}
$sums | Set-Content (Join-Path $release "SHA256SUMS.txt") -Encoding ASCII

if (-not $SkipZip) {
    $setupZip = Join-Path $artifacts "AuroraAudio-$version-$Runtime-setup.zip"
    $portableZip = Join-Path $artifacts "AuroraAudio-$version-$Runtime-portable.zip"
    if (Test-Path $setupZip) { Remove-Item $setupZip -Force }
    if (Test-Path $portableZip) { Remove-Item $portableZip -Force }
    Compress-Archive -Path (Join-Path $release "*") -DestinationPath $setupZip -CompressionLevel Optimal
    Compress-Archive -Path (Join-Path $payload "*") -DestinationPath $portableZip -CompressionLevel Optimal
    Write-Host ("Arsip: {0} ({1:N1} MB)" -f (Split-Path $setupZip -Leaf), ((Get-Item $setupZip).Length / 1MB))
    Write-Host ("Arsip: {0} ({1:N1} MB)" -f (Split-Path $portableZip -Leaf), ((Get-Item $portableZip).Length / 1MB))
}

$total = (Get-ChildItem $payload -Recurse -File | Measure-Object).Count
Write-Host ("Selesai: {0} file payload, installer standalone {1:N1} MB -> {2}" -f $total, ((Get-Item $standalone).Length / 1MB), $standalone)
