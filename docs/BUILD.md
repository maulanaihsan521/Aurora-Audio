# BUILD & PACKAGING — AURORA AUDIO PROFESSIONAL v1.0.0

Semua perintah dijalankan dari root repo aktif (`C:\Users\lenovo\Projects\AuroraAudio`)
pada Windows PowerShell 5.1 atau lebih baru.

## 1. Prasyarat

| Kebutuhan | Keterangan |
|---|---|
| Windows 10/11 x64 | Target `net8.0-windows` + Core Audio COM |
| .NET 8 SDK | Di lingkungan ini tersedia lokal di `.tools\dotnet\dotnet.exe` (SDK 8.0.428, tanpa admin/PATH) |
| MSVC Build Tools 2022 | `C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools` dengan workload C++ dan Windows SDK `10.0.26100.0` |
| CMake + Ninja | Dibundel di dalam VS Build Tools (dipakai `scripts\build_native.cmd`) |
| Koneksi NuGet | Untuk restore `Microsoft.Data.Sqlite` dan paket xUnit (cache juga tersimpan di `%USERPROFILE%\.nuget\packages`) |

> Jika `.NET 8` sudah terpasang global di `PATH`, perintah `dotnet` biasa dapat dipakai sebagai
> pengganti `.\.tools\dotnet\dotnet.exe`.

## 2. Build Native (C++20)

```powershell
scripts\build_native.cmd
```

Skrip memanggil `vcvars64.bat`, mengonfigurasi CMake generator Ninja ke `artifacts\build\native`
(`-DAURORA_BUILD_TESTS=ON`, `Release`), lalu membangun:

- `artifacts\native\win-x64\AuroraAudioNative.dll` — DSP, analyzer, loopback engine, device detection, bridge `aurora_*`
- `artifacts\native\win-x64\AuroraAudioAPO.dll` — EFX APO opsional
- `artifacts\build\native\tests\{dsp,device,apo}_tests.exe`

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

### Native (wajib working directory `artifacts\native\win-x64` agar DLL ditemukan)

```powershell
$root = (Get-Location).Path
foreach ($t in 'dsp_tests.exe','device_tests.exe','apo_tests.exe') {
    $p = Start-Process -FilePath "$root\artifacts\build\native\tests\$t" `
        -WorkingDirectory "$root\artifacts\native\win-x64" -NoNewWindow -PassThru -Wait
    "$t exit=$($p.ExitCode)"
}
# Hasil terverifikasi:
#   dsp_tests.exe    -> 95 checks, 0 failures
#   device_tests.exe -> 31 checks, 0 failures (live COM/Core Audio + pending-params DSP)
#   apo_tests.exe    -> 41 checks, 0 failures (tanpa perubahan registry)
```

`apo_tests.exe` **tidak** mendaftarkan APO ke sistem; ia hanya memuat DLL dan menguji kontrak COM.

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
```

Langkah skrip:

1. `dotnet publish` aplikasi **self-contained** `win-x64` → `artifacts\release\payload\`.
2. Menyalin `docs\*.md`, `README.md`, `ENVIRONMENT_REPORT.md`, `PROJECT_PLAN.md`, dan `LICENSE` ke payload.
3. Membuat arsip payload tertanam `artifacts\build\AuroraAudio.Payload.zip` (63,7 MB).
4. `dotnet publish` installer `AuroraAudio.Setup` sebagai **single-file self-contained terkompresi**
   dengan `-p:AuroraPayloadZip=<arsip>` → arsip payload ditanam sebagai `EmbeddedResource`
   (`AuroraAudio.Payload.zip`) di `artifacts\release\AuroraAudio.Setup.exe`.
5. Verifikasi file wajib (`payload\AuroraAudio.exe`, `payload\AuroraAudio.dll`,
   `payload\native\win-x64\AuroraAudioNative.dll`, `payload\native\win-x64\AuroraAudioAPO.dll`),
   pastikan installer standalone > 50 MB, lalu salin ke
   **`artifacts\AuroraAudio-1.0.0-win-x64-Setup.exe`** (97,2 MB, aset publikasi utama).
6. Menulis `artifacts\release\SHA256SUMS.txt` dan membuat arsip ZIP:
   - `artifacts\AuroraAudio-1.0.0-win-x64-setup.zip` (isi `artifacts\release`: installer standalone + payload + checksum)
   - `artifacts\AuroraAudio-1.0.0-win-x64-portable.zip` (isi `payload` saja)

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
  dokumen, screenshot (`artifacts/screenshots`), serta `LICENSE`.
- Paket rilis (installer standalone `AuroraAudio-1.0.0-win-x64-Setup.exe`, `-setup.zip`,
  `-portable.zip`, `SHA256SUMS.txt`) diunggah sebagai aset **GitHub Releases** tag `v1.0.0`,
  bukan ke dalam riwayat Git.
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
scripts\build_native.cmd
.\.tools\dotnet\dotnet.exe build AuroraAudio.sln -c Debug -v q -nologo
```

## 10. Catatan

- Di lingkungan ini, folder asli `C:\Users\lenovo\Music\APLIKASI AURORA AUDIO` tidak dapat ditulis
  karena Windows Defender Controlled Folder Access; gunakan salinan di `C:\Users\lenovo\Projects\AuroraAudio`.
- Jangan menjalankan installer dari dalam folder tujuan (sumber = tujuan akan ditolak).
