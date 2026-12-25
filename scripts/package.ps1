param(
    [string]$Configuration = "Release",
    [string]$Runtime = "win-x64",
    [switch]$SkipZip,
    [string]$SignPfx = $env:AURORA_SIGN_PFX,
    [string]$SignPfxPassword = $env:AURORA_SIGN_PFX_PASSWORD,
    [string]$SignThumbprint = $env:AURORA_SIGN_THUMBPRINT,
    [string]$TimestampUrl = "http://timestamp.digicert.com"
)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

# .NET SDK: AURORA_DOTNET -> .tools\dotnet\dotnet.exe (lingkungan lokal) -> dotnet di PATH (CI/mesin lain)
$dotnet = $env:AURORA_DOTNET
if (-not $dotnet) {
    $localDotnet = Join-Path $root ".tools\dotnet\dotnet.exe"
    if (Test-Path -LiteralPath $localDotnet) { $dotnet = $localDotnet }
}
if (-not $dotnet) {
    $dotnetCmd = Get-Command dotnet.exe -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($dotnetCmd) { $dotnet = $dotnetCmd.Source }
}
if (-not $dotnet -or -not (Test-Path -LiteralPath $dotnet)) {
    throw ".NET 8 SDK tidak ditemukan. Atur AURORA_DOTNET, sediakan .tools\dotnet\dotnet.exe, atau pasang dotnet di PATH."
}
Write-Host "[tool] dotnet: $dotnet"

# Penandatanganan Authenticode OPSIONAL (default: tidak aktif -> paket unsigned).
# Aktif bila AURORA_SIGN_PFX (file .pfx + AURORA_SIGN_PFX_PASSWORD) atau AURORA_SIGN_THUMBPRINT diisi.
function Find-SignTool {
    $kits = Join-Path ${env:ProgramFiles(x86)} "Windows Kits\10\bin"
    if (Test-Path -LiteralPath $kits) {
        $dirs = Get-ChildItem -LiteralPath $kits -Directory -ErrorAction SilentlyContinue |
            Where-Object { $_.Name -match '^\d+\.\d+\.\d+\.\d+$' } |
            Sort-Object { [version]$_.Name } -Descending
        foreach ($dir in $dirs) {
            $exe = Join-Path $dir.FullName "x64\signtool.exe"
            if (Test-Path -LiteralPath $exe) { return $exe }
        }
    }
    $cmd = Get-Command signtool.exe -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($cmd) { return $cmd.Source }
    return $null
}

$signingEnabled = [bool](($SignPfx -and $SignPfx.Trim()) -or ($SignThumbprint -and $SignThumbprint.Trim()))
$signtool = $null
if ($signingEnabled) {
    if ($SignPfx -and $SignPfx.Trim()) {
        if (-not (Test-Path -LiteralPath $SignPfx)) { throw "Sertifikat PFX tidak ditemukan: $SignPfx" }
    } elseif (-not ($SignThumbprint -replace '[^0-9A-Fa-f]', '')) {
        throw "AURORA_SIGN_THUMBPRINT tidak valid."
    }
    $signtool = Find-SignTool
    if (-not $signtool) { throw "signtool.exe tidak ditemukan (pasang Windows SDK Signing Tools)." }
    Write-Host "[sign] Penandatanganan Authenticode aktif: $signtool"
} else {
    Write-Host "[sign] Dilewati (tanpa sertifikat; paket tidak ditandatangani)."
}

function Invoke-SignFile([string]$filePath) {
    if (-not $signingEnabled) { return }
    if (-not (Test-Path -LiteralPath $filePath)) { throw "File untuk ditandatangani tidak ditemukan: $filePath" }
    $signArgs = @("sign", "/fd", "SHA256")
    if ($SignPfx -and $SignPfx.Trim()) {
        $signArgs += @("/f", $SignPfx)
        if ($SignPfxPassword) { $signArgs += @("/p", $SignPfxPassword) }
    } else {
        $thumb = $SignThumbprint -replace '[^0-9A-Fa-f]', ''
        $signArgs += @("/sha1", $thumb)
    }
    if ($TimestampUrl) { $signArgs += @("/tr", $TimestampUrl, "/td", "SHA256") }
    $signArgs += $filePath
    $signOut = & $signtool @signArgs 2>&1
    $signCode = $LASTEXITCODE
    $signOut | ForEach-Object { Write-Host $_ }
    if ($signCode -ne 0) { throw "signtool gagal untuk $filePath (exit $signCode)." }
    $sig = Get-AuthenticodeSignature -LiteralPath $filePath
    if (-not $sig.SignerCertificate) { throw "Verifikasi tanda tangan gagal (SignerCertificate kosong): $filePath" }
    Write-Host ("[sign] {0} -> status={1} | {2} | thumbprint {3}" -f (Split-Path $filePath -Leaf), $sig.Status,
        $sig.SignerCertificate.Subject, $sig.SignerCertificate.Thumbprint)
    if ($sig.Status -ne "Valid" -and $sig.Status -ne "UnknownError") {
        throw "Status tanda tangan tidak diharapkan untuk $filePath : $($sig.Status)"
    }
}

$version = "1.0.0"
$release = Join-Path $root "artifacts\release"
$payload = Join-Path $release "payload"
$artifacts = Join-Path $root "artifacts"

if (Test-Path -LiteralPath $release) { Remove-Item -LiteralPath $release -Recurse -Force }
New-Item -ItemType Directory -Force -Path $payload | Out-Null

Write-Host "[1/6] Publish aplikasi self-contained ($Runtime)..."
& $dotnet publish "src\desktop\AuroraAudio.App\AuroraAudio.App.csproj" `
    -c $Configuration -r $Runtime --self-contained true `
    -p:DebugType=None -p:DebugSymbols=false -o $payload --nologo -v q
if ($LASTEXITCODE -ne 0) { throw "Publish aplikasi gagal ($LASTEXITCODE)" }
Invoke-SignFile (Join-Path $payload "AuroraAudio.exe")

Write-Host "[2/6] Menyalin dokumentasi ke payload..."
$docOut = Join-Path $payload "docs"
New-Item -ItemType Directory -Force -Path $docOut | Out-Null
if (Test-Path -LiteralPath "docs") { Copy-Item "docs\*.md" $docOut -Force -ErrorAction SilentlyContinue }
foreach ($doc in @("README.md", "ENVIRONMENT_REPORT.md", "PROJECT_PLAN.md", "LICENSE")) {
    if (Test-Path -LiteralPath $doc) { Copy-Item $doc (Join-Path $payload $doc) -Force }
}

Write-Host "[3/6] Membuat arsip payload tertanam..."
$buildDir = Join-Path $artifacts "build"
New-Item -ItemType Directory -Force -Path $buildDir | Out-Null
$embedZip = Join-Path $buildDir "AuroraAudio.Payload.zip"
if (Test-Path -LiteralPath $embedZip) { Remove-Item -LiteralPath $embedZip -Force }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($payload, $embedZip, [System.IO.Compression.CompressionLevel]::Optimal, $false)
if (-not (Test-Path -LiteralPath $embedZip)) { throw "Arsip payload tertanam gagal dibuat" }
Write-Host ("      arsip payload: {0:N1} MB" -f ((Get-Item -LiteralPath $embedZip).Length / 1MB))

Write-Host "[4/6] Publish installer single-file self-contained (payload tertanam)..."
& $dotnet publish "src\installer\AuroraAudio.Setup\AuroraAudio.Setup.csproj" `
    -c $Configuration -r $Runtime --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false `
    -p:AuroraPayloadZip="$embedZip" `
    -o $release --nologo -v q
if ($LASTEXITCODE -ne 0) { throw "Publish installer gagal ($LASTEXITCODE)" }
Invoke-SignFile (Join-Path $release "AuroraAudio.Setup.exe")

Write-Host "[5/6] Verifikasi payload & installer standalone..."
$required = @(
    "AuroraAudio.Setup.exe",
    "payload\AuroraAudio.exe",
    "payload\AuroraAudio.dll",
    "payload\native\win-x64\AuroraAudioNative.dll",
    "payload\native\win-x64\AuroraAudioAPO.dll"
)
foreach ($rel in $required) {
    if (-not (Test-Path -LiteralPath (Join-Path $release $rel))) { throw "File rilis hilang: $rel" }
}
$setupPath = Join-Path $release "AuroraAudio.Setup.exe"
if ((Get-Item -LiteralPath $setupPath).Length -lt 50MB) { throw "Installer tidak membawa payload tertanam (ukuran terlalu kecil)" }
$standalone = Join-Path $artifacts "AuroraAudio-$version-$Runtime-Setup.exe"
if (Test-Path -LiteralPath $standalone) { Remove-Item -LiteralPath $standalone -Force }
Copy-Item -LiteralPath $setupPath -Destination $standalone -Force

Write-Host "[6/6] Checksum dan arsip..."
$sums = Get-ChildItem -LiteralPath $release -Recurse -File | Where-Object { $_.Name -ne "SHA256SUMS.txt" } | Sort-Object FullName | ForEach-Object {
    $hash = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    $rel = $_.FullName.Substring($release.Length + 1).Replace('\', '/')
    "$hash  $rel"
}
$sums | Set-Content (Join-Path $release "SHA256SUMS.txt") -Encoding ASCII

if (-not $SkipZip) {
    $setupZip = Join-Path $artifacts "AuroraAudio-$version-$Runtime-setup.zip"
    $portableZip = Join-Path $artifacts "AuroraAudio-$version-$Runtime-portable.zip"
    if (Test-Path -LiteralPath $setupZip) { Remove-Item -LiteralPath $setupZip -Force }
    if (Test-Path -LiteralPath $portableZip) { Remove-Item -LiteralPath $portableZip -Force }
    Compress-Archive -Path (Join-Path $release "*") -DestinationPath $setupZip -CompressionLevel Optimal
    Compress-Archive -Path (Join-Path $payload "*") -DestinationPath $portableZip -CompressionLevel Optimal
    Write-Host ("Arsip: {0} ({1:N1} MB)" -f (Split-Path $setupZip -Leaf), ((Get-Item -LiteralPath $setupZip).Length / 1MB))
    Write-Host ("Arsip: {0} ({1:N1} MB)" -f (Split-Path $portableZip -Leaf), ((Get-Item -LiteralPath $portableZip).Length / 1MB))
}

$total = (Get-ChildItem -LiteralPath $payload -Recurse -File | Measure-Object).Count
$signLabel = if ($signingEnabled) { "ditandatangani (Authenticode)" } else { "tidak ditandatangani" }
Write-Host ("Selesai: {0} file payload, installer standalone {1:N1} MB ({2}) -> {3}" -f $total, ((Get-Item -LiteralPath $standalone).Length / 1MB), $signLabel, $standalone)
