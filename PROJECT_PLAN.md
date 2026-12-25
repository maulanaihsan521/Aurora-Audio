# PROJECT PLAN — AURORA AUDIO PROFESSIONAL v1.0.0

Dokumen ini memetakan roadmap 12 fase, status aktual, dan batas verifikasi yang jujur.

## 1. Tujuan Produk

Aplikasi audio Windows 10/11 x64 bergaya **AURORA AUDIO PROFESSIONAL** dengan:

- stack wajib: **C# WPF (.NET 8) + MVVM + SQLite** untuk UI/persistensi, **C++20 + CMake + Windows SDK/Core Audio COM** untuk audio native;
- 10 halaman UI: Dashboard, Equalizer, Parametric EQ, Effects, Headphone, Devices, Presets, Diagnostics, Settings, About;
- 12 preset built-in, profil koreksi headphone, import/export preset, riwayat diagnostik, log aktivitas;
- seluruh angka audio/latency/CPU/APO berasal dari pengukuran nyata atau ditampilkan **"Belum tersedia."** — tanpa fabrikasi.

## 2. Prinsip yang Dipegang

1. **Real-time safety**: jalur audio (thread capture, `DspProcessor::Process`, `APOProcess`) bebas alokasi heap, I/O file/jaringan, logging, UI, database, dan blocking lock.
2. **Kejujuran data**: `Not Available` / `Not Tested` / `Registered (not verified)` lebih diutamakan daripada angka palsu.
3. **Persetujuan eksplisit**: tidak ada instalasi driver, registrasi APO, perubahan registry sistem, atau operasi admin tanpa persetujuan pengguna.
4. **Desain setia referensi**: palet biru muda, sidebar dengan logo Aurora, kartu putih-radius besar, grafik kurva/equalizer khas, font Inter, dukungan tema gelap.

## 3. Roadmap & Status

| Fase | Isi | Status | Bukti / Catatan |
|---|---|---|---|
| 0 | Audit lingkungan | **Selesai** | `ENVIRONMENT_REPORT.md` |
| 1 | Rencana proyek | **Selesai** | Dokumen ini |
| 2 | Pembuatan solusi (8 proyek) | **Selesai** | `AuroraAudio.sln`, build 0 warning/0 error |
| 3 | Core + native C++20 (DSP, analyzer, device, engine, APO) | **Selesai (kode & uji unit)** | `src\native`, **173** check native lulus (95 DSP + 31 device + 47 APO) |
| 4 | UI WPF sesuai desain referensi | **Selesai** | 10 halaman, 2 tema, 20 screenshot |
| 5 | Device detection (Core Audio COM + notifikasi) | **Selesai** | 17 output + 6 input terdeteksi live |
| 6 | DSP (grafik 10/15/31, parametrik 16 filter, efek, headphone, driver) | **Selesai** | `dsp_tests` 95 checks, 96 uji .NET |
| 7 | Engine loopback WASAPI + analyzer real-time | **Selesai** | Live 48 kHz / 2 ch / 32-bit float / FFT 4096; multi-tone uji 100 Hz / 1 kHz / 4 kHz / 10 kHz terdeteksi sebagai 4 peak spectrum (`Peak -4.6 dBFS`, `RMS -12.6 dBFS`, 0 clipped) |
| 8 | APO endpoint EFX (opsional) | **Kontrak selesai; aktivasi BELUM TERVERIFIKASI** | `AuroraAudioAPO.dll`, `apo_tests` 47 check (41 kontrak + 6 seqlock shared-parameter); tidak didaftarkan ke registry |
| 9 | Integrasi UI ↔ native ↔ SQLite | **Selesai** | Dashboard/Devices/Diagnostics/Presets memakai data nyata |
| 10 | Fitur lanjutan (import/export, diagnostik, startup, tema) | **Selesai** | `PresetTransfer`, `DiagnosticService`, `StartupRegistrationService` |
| 11 | QA otomatis + screenshot | **Selesai** | 96 uji .NET, 173 check native, 20 PNG, CI GitHub Actions hijau |
| 12 | Installer, dokumentasi, paket rilis | **Selesai (paket lokal, belum diuji di mesin bersih)** | `artifacts\release`, zip setup & portable, dokumen |
| 13 | Review stabilitas, performa & tipografi (iterasi 24 Des 2026) | **Selesai** | Dashboard 57,9% → 24,8–33,5% one-core; skala font bulat; 89 uji .NET |
| 14 | Review responsivitas, lisensi & publikasi (iterasi 24–25 Des 2026) | **Selesai** | Jendela muat work area 125%; halaman dapat digulir; layout 1150–1672 px terverifikasi; 96 uji .NET; MIT License; rilis GitHub + paket ZIP |
| 15 | Installer single-file dengan payload tertanam (25 Des 2026) | **Selesai** | `AuroraAudio-1.0.0-win-x64-Setup.exe` ± 97 MB (payload + runtime tertanam); terverifikasi dari folder terisolasi: instal → live → uninstall |
| 16 | CI, build native portabel, signing hook opsional, E2E startup (25 Des 2026) | **Selesai** | `.github/workflows/ci.yml` hijau (run `51765035030`); `scripts\build_native.ps1` + `test_native.ps1`; hook Authenticode diuji dengan self-signed; E2E HKCU Run "Mulai otomatis" dari UI terpasang |

## 4. Peta Deliverable

| Deliverable | Lokasi |
|---|---|
| Solusi .NET | `AuroraAudio.sln` |
| Aplikasi WPF | `src\desktop\AuroraAudio.App` |
| Core model/kontrak/DSP mapping | `src\desktop\AuroraAudio.Core` |
| SQLite store | `src\desktop\AuroraAudio.Infrastructure` |
| Layanan (engine, device, diagnostik, APO status) | `src\desktop\AuroraAudio.Services` |
| ViewModels (MVVM) | `src\desktop\AuroraAudio.ViewModels` |
| Views + kontrol gambar kustom | `src\desktop\AuroraAudio.Views` |
| Native C++20 | `src\native` |
| Installer/uninstaller | `src\installer\AuroraAudio.Setup` |
| Uji .NET | `tests\AuroraAudio.Tests` |
| Native DLL | `artifacts\native\win-x64\` |
| Skema SQL referensi | `database\schema.sql` |
| Screenshot | `artifacts\screenshots\` |
| Paket rilis | `artifacts\release\`, `artifacts\AuroraAudio-1.0.0-win-x64-Setup.exe`, `artifacts\AuroraAudio-1.0.0-win-x64-*.zip`, GitHub Releases |
| Lisensi | `LICENSE` (MIT) |
| Repositori publik | <https://github.com/maulanaihsan521/Aurora-Audio> |
| Dokumentasi | `README.md`, `docs\*.md`, laporan ini |

## 5. Matriks Penerimaan (Verified vs Unverified)

| Kriteria | Status | Keterangan |
|---|---|---|
| Build bersih .NET 8 + C++20 | **Terverifikasi** | 0 warning, 0 error |
| UI 10 halaman + 2 tema sesuai desain | **Terverifikasi** | Screenshot terang/gelap di `artifacts\screenshots` |
| Tata letak responsif 1150–1672 px & jendela 125% | **Terverifikasi** | Render 1520×848, 1366×728, 1150×700, 1672×941 (terang & gelap); jendela nyata 1520×848 di (8,8)–(1528,856) |
| Lisensi open source | **Terverifikasi** | MIT License (`LICENSE`), repo publik & GitHub Releases |
| Deteksi endpoint audio nyata | **Terverifikasi** | COM Core Audio live |
| DSP + analyzer pada sinyal live | **Terverifikasi** | Loopback 48 kHz menangkap multi-tone 100 Hz / 1 kHz / 4 kHz / 10 kHz: 4 peak spectrum, Peak −4.6 dBFS, RMS −12.6 dBFS, 0 clip (`artifacts\qa\live-shots`) |
| Persistensi SQLite 10 tabel + seed 12 preset | **Terverifikasi** | Uji unit + DB runtime |
| Import/export preset dengan validasi | **Terverifikasi** | `PresetTransferTests` |
| Installer standalone + uninstaller | **Terverifikasi (sandbox)** | EXE ± 97 MB dengan payload tertanam di folder terisolasi → instal 263 file → aplikasi live → uninstall/self-uninstall bersih; build final diverifikasi ulang |
| CI GitHub Actions (build + tes + smoke packaging) | **Terverifikasi** | `windows-latest`, run `51765035030` commit `727e257` (25 Des 2026) sukses: native build, 3 suite native, 96 xUnit, publish self-contained + installer |
| Startup with Windows (opsional) | **Terverifikasi (E2E, 25 Des 2026)** | Toggle Settings → konfirmasi "Lanjutkan" → HKCU Run `AuroraAudioProfessional` = `"…\AuroraAudio.exe" --minimized` + SQLite `start_with_windows=true`; perintah Run dijalankan → jendela minimized; toggle off → Run dihapus + DB false |
| Hook signing Authenticode | **Terverifikasi (self-signed)** | `package.ps1 -SignPfx`/env: kedua EXE ditandatangani `signtool`, sandbox install 264 file + uninstall bersih; sertifikat uji dihapus; rilis publik tetap unsigned |
| APO system-wide aktif di endpoint nyata | **BELUM TERVERIFIKASI** | Butuh admin, registry HKLM, restart audio, endpoint fisik |
| Latency streaming | **Tidak tersedia di platform** | Shared-mode `GetStreamLatency() = 0` |
| Instalasi di mesin bersih tanpa .NET | **Belum diuji manual** | Installer standalone self-contained (runtime + payload tertanam) terverifikasi di folder terisolasi tanpa payload/.NET pada mesin ini |

## 6. Rencana Lanjutan (Pasca-1.0.0)

1. Uji APO pada endpoint nyata di mesin uji terpisah: backup registry, daftarkan, restart audio, ukur output, rollback — hanya dengan persetujuan admin.
2. Validasi loudness berbasis LUFS (ITU-R BS.1770) untuk mode Loudness.
3. Uji hot-plug multi-device dan multi-bahasa UI.
4. Code signing dengan sertifikat tepercaya (hook Authenticode di `scripts\package.ps1` sudah tersedia & teruji dengan self-signed) serta installer MSI/MSIX bila diperlukan.
5. Telemetri lokal opsional (opt-in) untuk statistik underrun.
