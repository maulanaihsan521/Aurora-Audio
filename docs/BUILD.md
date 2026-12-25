# BUILD & PACKAGING — AURORA AUDIO PROFESSIONAL v1.0.0

Semua perintah dijalankan dari root repo aktif (`C:\Users\lenovo\Projects\AuroraAudio`)
pada Windows PowerShell 5.1 atau lebih baru.

## 1. Prasyarat

| Kebutuhan | Keterangan |
|---|---|
| Windows 10/11 x64 | Target `net8.0-windows` + Core Audio COM |
| .NET 8 SDK | Resolusi `scripts\package.ps1`: `AURORA_DOTNET` → `.tools\dotnet\dotnet.exe` (SDK 8.0.428 lokal di lingkungan ini) → `dotnet` di `PATH` (CI/global). Untuk build manual di dokumen ini dipakai `.\.tools\dotnet\dotnet.exe` |
| MSVC Build Tools 2022 / Visual Studio | `scripts\build_native.ps1` menemukan Visual Studio lewat `vswhere -products * -all -prerelease` (Build Tools, Community, Professional, Enterprise, VS 2019/2022+) dengan fallback path standar. Override: `AURORA_VS_DIR`. Di mesin ini: `C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools` (MSVC 14.44, Windows SDK `10.0.26100.0`) |
| CMake + Ninja | Diambil dari instalasi Visual Studio (`Common7\IDE\CommonExtensions\Microsoft\CMake\...`) atau `PATH`; override `AURORA_CMAKE` / `AURORA_NINJA`. Terverifikasi pada VS Build Tools 2022 dan VS 2026 Enterprise di runner CI |
| Koneksi NuGet | Untuk restore `Microsoft.Data.Sqlite` dan paket xUnit (cache juga tersimpan di `%USERPROFILE%\.nuget\packages`) |

> Jika `.NET 8` sudah terpasang global di `PATH`, perintah `dotnet` biasa dapat dipakai sebagai
> pengganti `.\.tools\dotnet\dotnet.exe`.

## 2. Build Native (C++20)

```powershell
scripts\build_native.cmd                                           # pembungkus tipis (wrapper) ke PowerShell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\build_native.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\build_native.ps1 -Clean
```

`scripts\build_native.ps1` (portabel):

1. Menemukan Visual Studio / Build Tools lewat `vswhere` (semua produk) atau `AURORA_VS_DIR`, lalu
   `vcvars64.bat`; menemukan `cmake.exe` dan `ninja.exe` dari VS atau `PATH`.
2. Menulis file `.cmd` sementara di `%TEMP%` yang memanggil `vcvars64.bat`, mengonfigurasi CMake
   generator Ninja ke `artifacts\build\native` (`-DCMAKE_BUILD_TYPE=Release`, `-DAURORA_BUILD_TESTS=ON`,
   compiler `cl`), lalu `cmake --build` (file sementara dihapus di blok `finally`).
3. Menyalin hasil ke `artifacts\native\win-x64\`:
   - `AuroraAudioNative.dll` — DSP, analyzer, loopback engine, device detection, bridge `aurora_*`
   - `AuroraAudioAPO.dll` — EFX APO opsional
4. Meninggalkan executable tes di `artifacts\build\native\tests\{dsp,device,apo}_tests.exe`.

Terverifikasi: build bersih `-Clean` di mesin ini selesai ± 16 dtk (21 target); build inkremental
± 6–7 dtk; pada runner CI (VS 2026 Enterprise) juga 21 target sukses.

Konfigurasi manual (bila CMake/Ninja ada di `PATH`):

```powershell
cmake -S src\native -B artifacts\build\native -G Ninja -DCMAKE_BUILD_TYPE=Release -DAURORA_BUILD_TESTS=ON
cmake --build artifacts\build\native
```

## 3. Build Solusi (.NET / WPF)

```powershell
.\.tools\dotnet\dotnet.exe build AuroraAudio.sln -c Debug -v q -nologo
```

Hasil terverifikasi: **Build succeeded, 0 Warning(s), 0 Error(s)** untuk 8 proyek
(Core, Infrastructure, Services, ViewModels, Views, App, Setup, Tests).

`AuroraAudio.App` menyalin `artifacts\native\win-x64\AuroraAudioNative.dll` dan `AuroraAudioAPO.dll`
ke output (`bin\Debug\net8.0-windows\native\win-x64\`). Jalankan build native lebih dulu bila
DLL belum ada.

## 4. Menjalankan Aplikasi

```powershell
# Dari build Debug (apphost AuroraAudio.exe memerlukan dotnet di PATH; gunakan host lokal)
.\.tools\dotnet\dotnet.exe src\desktop\AuroraAudio.App\bin\Debug\net8.0-windows\AuroraAudio.dll

# Dengan database eksplisit dan halaman awal tertentu
.\.tools\dotnet\dotnet.exe src\desktop\AuroraAudio.App\bin\Debug\net8.0-windows\AuroraAudio.dll --db artifacts\qa\dev.db --page equalizer
```

Database default dibuat otomatis di `%LOCALAPPDATA%\AuroraAudio\aurora.db` saat pertama kali jalan.

## 5. Pengujian

### .NET (xUnit)

```powershell
.\.tools\dotnet\dotnet.exe test tests\AuroraAudio.Tests\AuroraAudio.Tests.csproj -c Debug --nologo
# Hasil terverifikasi: Passed! - Failed: 0, Passed: 96, Skipped: 0, Total: 96
```

Uji `SqliteStoreTests` memakai database sementara di `%TEMP%` dan membersihkannya setelah selesai.

### Native (satu perintah untuk ketiga suite)

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\test_native.ps1
```

`scripts\test_native.ps1` menjalankan `dsp_tests.exe`, `device_tests.exe <AuroraAudioNative.dll>`,
dan `apo_tests.exe <AuroraAudioAPO.dll>` dengan working directory `artifacts\native\win-x64`,
mencetak keluaran tiap suite, dan exit 0 hanya jika ketiganya lulus. Hasil terverifikasi
(25 Des 2026, mesin dengan endpoint audio):

```text
dsp_tests.exe    -> 95 checks, 0 failures
device_tests.exe -> 31 checks, 0 failures, 0 skipped   (live COM/Core Audio + pending-params DSP)
apo_tests.exe    -> 47 checks, 0 failures               (41 kontrak COM/APO + 6 shared-parameter seqlock)
```

- `device_tests.exe`: pada mesin/runner **tanpa endpoint render default** (mis. CI headless), cek
  live loopback/playback dilaporkan `[skip]` dan tidak menggagalkan suite; enumerasi perangkat
  tetap diuji. Pada mesin dengan endpoint render default, uji live berjalan penuh (gain EQ +12 dB
  terukur +12,15…+12,16 dB setelah window analyzer stabil).
- `apo_tests.exe`: **tidak** mendaftarkan APO ke sistem; hanya memuat DLL lewat `LoadLibrary` +
  `DllGetClassObject` dan menguji kontrak COM/APO. Enam check tambahan menguji jalur shared-parameter
  seqlock pada mapping unik tes (`AURORA_SHARED_PARAMS_NAME`, `Local\AuroraAudio.SharedParams.test-<pid>`):
  mapping dibuat/dipetakan, APO membaca preamp −12 dB, dan membaca ulang setelah sequence berubah —
  sehingga tidak terganggu dan tidak mengganggu blok aplikasi yang sedang berjalan.
- Total check native: **173** (95 DSP + 31 device + 47 APO).

## 5b. Integrasi Berkelanjutan (CI — GitHub Actions)

Workflow: `.github/workflows/ci.yml` (nama **CI**), pemicu `push` ke `main` dan tag `v*`,
`pull_request`, serta `workflow_dispatch`; konkurensi per-ref dengan `cancel-in-progress` dan izin
`contents: read`.

Job tunggal `Build & test (Windows x64)` di `windows-latest` (timeout 45 menit):

| Langkah | Perintah |
|---|---|
| Checkout | `actions/checkout@v7` |
| Setup .NET 8 SDK | `actions/setup-dotnet@v6` (`dotnet-version: '8.0.x'`) |
| Build native C++20 | `scripts\build_native.cmd` (MSVC + CMake + Ninja) |
| Tes native | `powershell -NoProfile -ExecutionPolicy Bypass -File scripts\test_native.ps1` |
| Build solusi Release | `dotnet build AuroraAudio.sln -c Release --nologo -v minimal` |
| Tes xUnit | `dotnet test tests\AuroraAudio.Tests\AuroraAudio.Tests.csproj -c Release --no-build --nologo -v minimal` |
| Smoke packaging | `powershell -NoProfile -ExecutionPolicy Bypass -File scripts\package.ps1 -SkipZip` |

- Status terverifikasi: run `51765035030` pada commit `727e257` (25 Des 2026) **success** — build
  native, 3 suite tes native (device live di-skip jujur karena runner tanpa endpoint render default),
  build Release, 96 xUnit, dan publish self-contained + installer single-file sukses.
- Badge status CI ada di bagian atas `README.md` (menampilkan status commit terbaru di `main`).
- `scripts\package.ps1` di CI memakai `dotnet` dari `PATH` (hasil `setup-dotnet`), bukan `.tools`.

## 6. Screenshot QA

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File artifacts\qa\shot.ps1 -Pages all -Theme light
powershell -NoProfile -ExecutionPolicy Bypass -File artifacts\qa\shot.ps1 -Pages all -Theme dark
```

- Ukuran render off-screen: **1672 × 941** (rasio referensi).
- Output: `artifacts\screenshots\{page}-{theme}.png` untuk 10 halaman:
  `dashboard, equalizer, parametric, effects, headphone, devices, presets, diagnostics, settings, about`.
- Argumen `-Pages` juga menerima daftar, mis. `equalizer,devices`; `-Out` dan `-Db` dapat diubah.
- Mode screenshot memakai database yang sama dengan argumen `--db` (default `artifacts\qa\aurora.db`);
  tema CLI dipaksakan setelah inisialisasi agar tidak tertimpa tema tersimpan.
- Durasi ± 11–12 detik untuk 10 halaman.

### Uji sinyal live (opsional — mengeluarkan suara ± 8 detik)

```powershell
# Multi-tone 8 detik: 100 Hz, 1 kHz, 4 kHz, 10 kHz (file: artifacts\qa\tone-multi.wav)
Start-Process powershell -ArgumentList '-NoProfile','-ExecutionPolicy','Bypass','-File',"$PWD\artifacts\qa\play_tone.ps1"
Start-Sleep -Milliseconds 400
powershell -NoProfile -ExecutionPolicy Bypass -File artifacts\qa\shot.ps1 -Pages dashboard,equalizer -Theme light -Out artifacts\qa\live-shots -Db artifacts\qa\live.db
```

- Hasil terverifikasi (24 Des 2026): dashboard menampilkan "Sinyal terdeteksi", 4 peak spectrum
  pada ±100 Hz / 1 kHz / 4 kHz / 10 kHz, `Peak -4.6 dBFS`, `RMS -12.6 dBFS`, `Clipped 0 sample`,
  `Shared Parameter Block Normal`, dan `Monitor Loopback Normal`.
- `artifacts\qa\tone-multi.wav` dihasilkan oleh `artifacts\qa\make_tone.py` (Python 3, hanya alat QA).
- Uji ini memakai endpoint output default; pastikan volume tidak mengganggu.

## 7. Packaging Rilis

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\package.ps1
# Opsi: -Configuration Release -Runtime win-x64 -SkipZip
# Opsional signing: -SignPfx <file.pfx> -SignPfxPassword <pw> | -SignThumbprint <sha1> [-TimestampUrl <url>]
```

`package.ps1` memilih .NET SDK berurutan: `$env:AURORA_DOTNET` → `.tools\dotnet\dotnet.exe` →
`dotnet` di `PATH`, mencetak `[tool] dotnet: ...` agar jelas mana yang dipakai.

Langkah skrip:

1. `dotnet publish` aplikasi **self-contained** `win-x64` → `artifacts\release\payload\`.
   *(Bila signing aktif, `payload\AuroraAudio.exe` ditandatangani di sini, sebelum payload diarsipkan.)*
2. Menyalin `docs\*.md`, `README.md`, `ENVIRONMENT_REPORT.md`, `PROJECT_PLAN.md`, dan `LICENSE` ke payload.
3. Membuat arsip payload tertanam `artifacts\build\AuroraAudio.Payload.zip` (± 63,7 MB).
4. `dotnet publish` installer `AuroraAudio.Setup` sebagai **single-file self-contained terkompresi**
   dengan `-p:AuroraPayloadZip=<arsip>` → arsip payload ditanam sebagai `EmbeddedResource`
   (`AuroraAudio.Payload.zip`) di `artifacts\release\AuroraAudio.Setup.exe`.
   *(Bila signing aktif, `AuroraAudio.Setup.exe` ditandatangani di sini.)*
5. Verifikasi file wajib (`payload\AuroraAudio.exe`, `payload\AuroraAudio.dll`,
   `payload\native\win-x64\AuroraAudioNative.dll`, `payload\native\win-x64\AuroraAudioAPO.dll`),
   pastikan installer standalone > 50 MB, lalu salin ke
   **`artifacts\AuroraAudio-1.0.0-win-x64-Setup.exe`** (± 97 MB, aset publikasi utama).
6. Menulis `artifacts\release\SHA256SUMS.txt` dan membuat arsip ZIP:
   - `artifacts\AuroraAudio-1.0.0-win-x64-setup.zip` (isi `artifacts\release`: installer standalone + payload + checksum)
   - `artifacts\AuroraAudio-1.0.0-win-x64-portable.zip` (isi `payload` saja)

### Penandatanganan Authenticode (opsional — bawaan tidak aktif)

Tanpa sertifikat, paket rilis **tidak ditandatangani** (sama seperti paket publik saat ini). Untuk
menandatangani dengan sertifikat code-signing Anda sendiri:

| Parameter PowerShell | Variabel lingkungan | Keterangan |
|---|---|---|
| `-SignPfx <path.pfx>` | `AURORA_SIGN_PFX` | Sertifikat PFX (disarankan); password via `-SignPfxPassword` / `AURORA_SIGN_PFX_PASSWORD` (bila ada) |
| `-SignThumbprint <sha1>` | `AURORA_SIGN_THUMBPRINT` | Thumbprint sertifikat di store Windows (`/sha1`) |
| `-TimestampUrl <url>` | — | Default `http://timestamp.digicert.com` (`/tr ... /td SHA256`) |

- `signtool.exe` dicari di `Windows Kits\10\bin\<versi>\x64\signtool.exe` (versi terbaru) atau `PATH`.
- Urutan: `payload\AuroraAudio.exe` → arsip payload → publish installer → `AuroraAudio.Setup.exe`,
  lalu verifikasi `Get-AuthenticodeSignature` (SignerCertificate harus ada; status harus `Valid` atau
  `UnknownError` untuk root self-signed yang belum dipercaya). Hanya EXE aplikasi dan installer yang
  ditandatangani; DLL native tidak.
- **Uji pipeline (25 Des 2026)**: sertifikat self-signed `CN=Aurora Audio Test Signing`
  (`New-SelfSignedCertificate -Type CodeSigningCert`, PFX sementara) → `package.ps1` exit 0, kedua EXE
  bertanda tangan (status `UnknownError` karena root belum dipercaya — diharapkan), sandbox install
  `--silent --sandbox` exit 0 (264 file), `AuroraAudio.exe` terpasang bertanda tangan dengan hash sama
  dengan payload, sandbox uninstall exit 0 dan folder terhapus. Sertifikat + PFX uji langsung dihapus;
  build publik final dibuat ulang tanpa tanda tangan.

> Installer standalone membawa runtime .NET 8 + seluruh payload di dalam satu EXE, mengekstrak payload
> ke `%TEMP%\AuroraAudioSetup\payload-<guid>` saat dijalankan lalu menghapusnya setelah selesai.
> Payload eksternal `.\payload` di samping installer atau `--source <folder>` tetap didukung.

> Folder `artifacts\release` dihapus dan dibuat ulang setiap kali `package.ps1` dijalankan.

## 8. Installer & Uninstaller

```powershell
# Uji aman tanpa menyentuh registry/shortcut/data pengguna (sandbox)
artifacts\release\AuroraAudio.Setup.exe --silent --sandbox --dir artifacts\qa\install-test
artifacts\release\AuroraAudio.Setup.exe --uninstall --silent --sandbox --dir artifacts\qa\install-test

# Uji installer standalone dari folder terisolasi (hanya 1 file, tanpa payload/.NET)
New-Item -ItemType Directory -Force artifacts\qa\isolated | Out-Null
Copy-Item artifacts\AuroraAudio-1.0.0-win-x64-Setup.exe artifacts\qa\isolated\
artifacts\qa\isolated\AuroraAudio-1.0.0-win-x64-Setup.exe --help
artifacts\qa\isolated\AuroraAudio-1.0.0-win-x64-Setup.exe --silent --sandbox --dir artifacts\qa\install-test
artifacts\qa\isolated\AuroraAudio-1.0.0-win-x64-Setup.exe --uninstall --silent --sandbox --dir artifacts\qa\install-test

# Instalasi per-user sesungguhnya (default %LOCALAPPDATA%\Programs\AuroraAudio)
artifacts\AuroraAudio-1.0.0-win-x64-Setup.exe            # klik dua kali: konfirmasi sekali
artifacts\AuroraAudio-1.0.0-win-x64-Setup.exe --silent   # otomatis penuh tanpa pertanyaan

# Uninstall (dari Start Menu atau folder instalasi)
"%LOCALAPPDATA%\Programs\AuroraAudio\AuroraAudio.Setup.exe" --uninstall
"%LOCALAPPDATA%\Programs\AuroraAudio\AuroraAudio.Setup.exe" --uninstall --remove-data
```

- **Installer standalone tidak memerlukan folder `payload`**; jika `payload` eksternal ada di samping
  EXE atau `--source <folder>` diberikan, sumber eksternal itu yang dipakai.
- Mode interaktif (klik dua kali) menanyakan konfirmasi sekali lalu menahan jendela dengan
  "Tekan Enter untuk menutup"; `--silent` tidak pernah menunggu input.
- Mode interaktif menampilkan rencana dan meminta konfirmasi.
- `--with-apo` / `--confirm-apo` (butuh Administrator) adalah satu-satunya jalur pendaftaran APO dan
  tetap meminta konfirmasi eksplisit; lihat `docs\APO_SETUP.md`.
- Daftar opsi lengkap: `artifacts\release\AuroraAudio.Setup.exe --help`.

## 8b. Publikasi GitHub (Open Source)

- Repositori: <https://github.com/maulanaihsan521/Aurora-Audio> (branch `main`, lisensi **MIT**).
- `.gitignore` mengabaikan `.tools/`, `bin/`, `obj/`, `artifacts/build`, `artifacts/native`,
  `artifacts/release`, `artifacts/qa`, dan `artifacts/*.zip`; yang di-commit hanya source, aset,
  dokumen, screenshot (`artifacts/screenshots`), workflow CI, serta `LICENSE`.
- Paket rilis (installer standalone `AuroraAudio-1.0.0-win-x64-Setup.exe`, `-setup.zip`,
  `-portable.zip`, `SHA256SUMS.txt`) diunggah sebagai aset **GitHub Releases** tag `v1.0.0`,
  bukan ke dalam riwayat Git.
- Setiap commit ke `main` memicu workflow CI; badge di README menampilkan status commit terbaru.
- Setelah `scripts\package.ps1` selesai dan sandbox lulus:

```powershell
git add -A
git commit -m "Aurora Audio Professional v1.0.0"
git remote add origin https://github.com/maulanaihsan521/Aurora-Audio.git
git tag -a v1.0.0 -m "Aurora Audio Professional v1.0.0"
git push -u origin main --tags
```

## 9. Build Bersih (Clean)

```powershell
Remove-Item artifacts\build, artifacts\native, artifacts\release -Recurse -Force -ErrorAction SilentlyContinue
Get-ChildItem src, tests -Recurse -Directory -Include bin,obj | Remove-Item -Recurse -Force
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\build_native.ps1 -Clean
.\.tools\dotnet\dotnet.exe build AuroraAudio.sln -c Debug -v q -nologo
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\test_native.ps1
.\.tools\dotnet\dotnet.exe test tests\AuroraAudio.Tests\AuroraAudio.Tests.csproj -c Debug --nologo
```

## 10. Catatan

- Di lingkungan ini, folder asli `C:\Users\lenovo\Music\APLIKASI AURORA AUDIO` tidak dapat ditulis
  karena Windows Defender Controlled Folder Access; gunakan salinan di `C:\Users\lenovo\Projects\AuroraAudio`.
- Jangan menjalankan installer dari dalam folder tujuan (sumber = tujuan akan ditolak).
