# ENVIRONMENT REPORT — AURORA AUDIO PROFESSIONAL v1.0.0

Tanggal audit: **24 Desember 2026** (diperbarui **25 Desember 2026** setelah review responsivitas & installer single-file)
Lokasi kerja aktif: `C:\Users\lenovo\Projects\AuroraAudio`
Lokasi asli (tidak dapat ditulis): `C:\Users\lenovo\Music\APLIKASI AURORA AUDIO`

> **Catatan relokasi:** Windows Defender **Controlled Folder Access** memblokir semua proses agen
> (dotnet, PowerShell, Python, OpenCode) untuk menulis ke folder asli di `Music`. Folder asli
> dipertahankan apa adanya (tidak dimodifikasi). Seluruh pekerjaan build, pengujian, screenshot,
> dan packaging dilakukan di salinan `C:\Users\lenovo\Projects\AuroraAudio`. Salin folder tersebut
> bila ingin memperbarui folder asli, atau berikan pengecualian Controlled Folder Access.

---

## 1. Host & OS

| Item | Nilai terverifikasi |
|---|---|
| Sistem operasi | Windows 11 Home x64, build `10.0.26300` |
| Shell | Windows PowerShell 5.1 |
| CPU | AMD Ryzen 3 4300U (4 logical processor) |
| RAM terlihat | ± 5,9 GB |
| Resolusi layar | 1920 × 1080 fisik @ 125% (work area WPF 1536 × 864 DIP; jendela aplikasi 1520 × 848 di posisi (8,8)) |
| Hak akses proses | Non-administrator (per-user) |
| Keamanan | Windows Defender Controlled Folder Access aktif |

## 2. Toolchain

| Komponen | Versi / Lokasi | Status |
|---|---|---|
| MSVC Build Tools | `14.44.35207` (`C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools`) | Terverifikasi |
| Windows SDK | `10.0.26100.0` | Terverifikasi |
| CMake / Ninja | CMake `3.31.6`, Ninja (bundled VS Build Tools) | Terverifikasi |
| .NET SDK | `8.0.428` lokal di `.tools\dotnet\dotnet.exe` (tanpa admin, tanpa ubah PATH) | Terverifikasi |
| .NET Runtime | .NET `8.0.34` (terlihat di Diagnostics) | Terverifikasi |
| Git | `2.55` | Terdeteksi |
| Python | `3.14.6` (alat bantu QA; bukan dependensi aplikasi) | Terdeteksi |
| Node.js | `22.23.1` (bukan dependensi aplikasi) | Terdeteksi |
| NuGet | `api.nuget.org` dapat diakses (restore xUnit + Microsoft.Data.Sqlite berhasil) | Terverifikasi |

## 3. Perangkat Audio (saat audit)

| Item | Nilai |
|---|---|
| Endpoint terdeteksi (Core Audio) | **17 output + 6 input = 23 endpoint** |
| Default output | `Speakers (Realtek(R) Audio)` — role Console |
| Default communications output | `TeamViewer In 1 (TeamViewer Audio)` — role Comms |
| Default input | `Microphone Array (Realtek(R) Audio)` — role Console, Multimedia, Communications |
| Format loopback | `48.000 Hz`, `2 ch`, `32-bit float` |
| FFT analyzer | `4096` titik, 64 band log 20 Hz–20 kHz |
| Default device period | `10,67 ms` (minimum period `3,00 ms`) |
| Stream latency | **Belum tersedia.** WASAPI shared-mode `GetStreamLatency()` mengembalikan `0 ms`; aplikasi tidak mengarang nilai |

> Jumlah dan nama endpoint dapat berubah saat perangkat dicolok/dicabut. Angka di atas adalah
> kondisi nyata saat audit.

## 4. Hasil Build & Uji yang Terverifikasi

| Pemeriksaan | Hasil |
|---|---|
| Build solusi (`Debug`, 8 proyek) | **Sukses — 0 warning, 0 error** |
| Native build (`scripts\build_native.cmd`, C++20) | **Sukses** → `artifacts\native\win-x64\AuroraAudioNative.dll` (91.136 byte) dan `AuroraAudioAPO.dll` (40.960 byte) |
| Unit test .NET (xUnit) | **96 lulus, 0 gagal** (termasuk 7 uji tata letak `MetricStripLayout`, 6 uji runtime ViewModel/layanan, dan 1 uji reset DSP) |
| Native `dsp_tests.exe` | **95 checks, 0 failures** |
| Native `device_tests.exe` (live COM/Core Audio + pending-params DSP) | **31 checks, 0 failures** (gain EQ +12 dB terukur +12,1…+14,0 dB) |
| Native `apo_tests.exe` (kontrak APO, tanpa registry) | **41 checks, 0 failures** |
| Engine loopback live | Berjalan: 48 kHz, 2 ch, 32-bit float, FFT 4096 |
| Uji sinyal live (multi-tone 100 Hz / 1 kHz / 4 kHz / 10 kHz) | **Terverifikasi** — loopback → DSP → analyzer menampilkan 4 peak pada frekuensi tersebut; `Peak -4.6 dBFS`, `RMS -12.6 dBFS`, `Frames 98.304`, `DSP 101.888`, `Clipped 0 sample`, `Shared Parameter Block Normal` (`artifacts\qa\live-shots`) |
| Screenshot UI | 20 PNG (10 halaman × tema terang/gelap) di `artifacts\screenshots` |
| Installer standalone (`AuroraAudio-1.0.0-win-x64-Setup.exe`) | **Terverifikasi** — 97,2 MB (101.961.088 byte), payload tertanam; dijalankan dari folder terisolasi berisi hanya EXE: `--help` exit 0, `--silent --sandbox` exit 0 (3,1 dtk, 263 file / 246,4 MB terpasang), interaktif via stdin exit 0, 0 folder temp tersisa |
| Installer sandbox (instal → jalankan aplikasi → uninstall) | **Sukses** — aplikasi terpasang live (window 1520×848 di (8,8), DPI 120, DB SQLite tertulis, exit 0); uninstall dari luar dan self-uninstall menghapus folder, 0 proses tertinggal |
| Uji interaktif aplikasi (start → window tampil → tutup) | **Sukses**, exit code `0`, log & DB SQLite tertulis |
| QA performa (payload Release, 8 detik, UI FPS 30) | **Dashboard 2000–2750 ms CPU / 24,8–33,5% one-core** (sebelum optimasi 4656 ms / 57,9–58,2%); halaman statis Equalizer/Presets 10–17% one-core; working set ±145–152 MB |
| QA tipografi | Seluruh `FontSize` XAML pada skala bulat 11·12·13·14·15·16·17·20·22·24 (+28/40); 20 PNG terang/gelap direview, stderr kosong |
| QA responsivitas | Render 1672×941, 1520×848, 1366×728, 1150×700 (terang & gelap) direview; jendela layar nyata `GetWindowRect` = (8,8)–(1528,856) 1520×848 pada DPI 120 (125%), screenshot 1920×1080 utuh, DB SQLite tertulis, aplikasi ditutup dengan exit code `0` |

## 5. Keterbatasan & Risiko yang Diakui

1. **Monitor loopback bukan pemrosesan system-wide.** Engine menangkap mix output default
   (WASAPI shared-mode loopback) → DSP → analyzer. Yang terdengar pengguna tidak diubah.
2. **APO system-wide opsional belum terdaftar dan belum diuji pada endpoint nyata.** DLL APO
   disertakan dan kontraknya lolos uji unit tanpa registry, tetapi aktivasi `audiodg.exe` tidak
   dapat diverifikasi di lingkungan ini tanpa persetujuan admin, perubahan registry HKLM, restart
   layanan audio/reboot, dan pengujian pada endpoint fisik.
3. **Latency shared mode tidak tersedia** (`0 ms` dari platform) → UI menampilkan
   "Belum tersedia." dan Diagnostics memberi status `Warning` secara jujur.
4. **Shared Parameter Block** dibuka dan parameter dipublikasikan oleh aplikasi setiap `ApplyParams`
   (terverifikasi: Diagnostics menampilkan `Normal` saat monitor berjalan). Pembacaan blok yang
   sama oleh `AuroraAudioAPO.dll` di dalam `audiodg.exe` lintas sesi **belum diuji** karena APO
   belum terdaftar/aktif.
5. **CPU Usage** adalah persentase CPU proses yang dinormalisasi terhadap jumlah logical core
   (`Process.TotalProcessorTime`), bukan pengukuran beban DSP native murni.
6. **Konten Loudness** berbasis RMS, bukan LUFS.
7. **Pengujian hanya pada satu mesin** (Ryzen 3 4300U, Realtek audio, 1 layar). Hot-plug,
   multi-monitor, dan endpoint eksotis belum diuji manual.
8. **Aplikasi belum ditandatangani secara digital** (instalasi per-user tanpa admin; SmartScreen dapat
   memberi peringatan saat menjalankan paket rilis).
9. **Publikasi**: repositori publik MIT di <https://github.com/maulanaihsan521/Aurora-Audio>; paket
   rilis dibagikan lewat GitHub Releases. Installer standalone sudah diuji di folder terisolasi
   (tanpa payload/.NET), tetapi instalasi manual di mesin bersih fisik belum diuji.

## 6. Kesimpulan Audit

Lingkungan **memenuhi syarat** untuk stack wajib (.NET 8 + WPF + C++20 + SQLite) dan seluruh
komponen dapat dibangun serta diuji secara lokal. Satu-satunya fitur yang secara sengaja
dilaporkan **belum terverifikasi** adalah aktivasi APO system-wide pada endpoint nyata.
