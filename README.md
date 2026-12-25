<p align="center">
  <img src="assets/logos/aurora-mark.png" alt="Aurora Audio" width="112">
</p>

<h1 align="center">AURORA AUDIO PROFESSIONAL</h1>
<p align="center"><strong>v1.0.0 · Windows 10/11 x64 · WPF (.NET 8) + C++20 Native Audio + SQLite</strong><br>
<i>Better Sound, Better Experience.</i></p>
<p align="center">
  <a href="LICENSE"><img src="https://img.shields.io/badge/lisensi-MIT-blue.svg" alt="Lisensi MIT"></a>
  <a href="https://github.com/maulanaihsan521/Aurora-Audio/releases/latest"><img src="https://img.shields.io/github/v/release/maulanaihsan521/Aurora-Audio?label=rilis" alt="Rilis terbaru"></a>
</p>

> ### Cakupan yang jujur — baca ini lebih dulu
> - **Monitor Loopback** menangkap output default Windows (WASAPI shared-mode loopback) lalu memprosesnya dengan DSP + analyzer secara **real-time untuk pemantauan**. Ini **tidak mengubah suara yang Anda dengar**.
> - **Pemrosesan system-wide** memerlukan APO (`AuroraAudioAPO.dll`). APO **disertakan dan kontraknya lolos uji unit**, tetapi **belum terdaftar dan belum diverifikasi pada endpoint nyata**. UI menampilkannya sebagai **"Not Available"**.
> - **Latency** aliran shared-mode dilaporkan platform sebagai `0 ms`, jadi aplikasi menampilkan **"Belum tersedia."** (tidak pernah dikarang).
> - **CPU Usage** = persentase CPU proses yang dinormalisasi jumlah logical core.
> - **Loudness** berbasis RMS, bukan LUFS.

---

## ✨ Fitur

| Area | Detail |
|---|---|
| **10 halaman UI** | Dashboard, Equalizer, Parametric EQ, Effects, Headphone, Devices, Presets, Diagnostics, Settings, About |
| **Desain & logo** | Tema biru muda setia referensi, logo Aurora, font Inter tertanam, kartu radius besar, grafik kustom `DrawingContext`, **tema terang & gelap**; skala tipografi bulat 11·12·13·14·15·16·17·20·22·24 |
| **Tata letak responsif** | Jendela menyesuaikan work area (termasuk layar 125%); area halaman dapat digulir; metric strip Dashboard membagi lebar ekstra atau membungkus ke baris baru; footer, hero, dan header grafik berelipsis rapi pada lebar 1150–1672 px |
| **Equalizer grafis** | Mode **10 / 15 / 31 band**, preamp −12…+12 dB, kurva respons dihitung dari koefisien biquad asli |
| **Parametric EQ** | Hingga **16 filter** (Peak, Low Shelf, High Shelf, High Pass, Low Pass, Band Pass, Notch, All Pass) |
| **Effects** | Bass Boost, Compressor, Limiter, Stereo Width/Mono Bass, Crossfeed, Surround, Loudness |
| **Headphone** | **6 profil** (Flat/Reference, Balanced Harman-style, Warm & Smooth, Bright & Detailed, Bass Focus, Studio Monitor) |
| **Presets** | **12 preset pabrik** (Flat, Vocal Clarity, Bass Boost, Rock, Pop, Jazz, Classical, Electronic, Hip-Hop, Acoustic, Movie Night, Gaming Immersion) + preset kustom, favorit, filter kategori, import/export JSON tervalidasi |
| **Devices** | Deteksi endpoint Core Audio nyata via COM + notifikasi hot-plug; badge role default (Console / Comms / Multimedia) yang tidak ambigu |
| **Diagnostics** | 10 pemeriksaan nyata (bridge DSP native, monitor loopback WASAPI, prosesor DSP, enumerasi endpoint, APO system-wide, shared parameter block, database SQLite, layanan audio Windows, koreksi headphone, pelaporan latency), ringkasan `Normal` / `Warning` / `Error` / `Not Available`, ekspor laporan, 80 log terbaru, 18 baris info sistem |
| **Persistensi** | SQLite (`Microsoft.Data.Sqlite`, tanpa ORM): **10 tabel aplikasi** + migrasi berversi, seed idempoten |
| **Native C++20** | WASAPI loopback engine, DSP (biquad + dinamika), FFT/analyzer 64 band, device manager COM, native bridge ABI v1, APO EFX |
| **Installer single-file** | `AuroraAudio-1.0.0-win-x64-Setup.exe` (97,2 MB): seluruh payload self-contained **tertanam di dalam EXE** — unduh satu file lalu jalankan dari folder mana pun; klik dua kali (konfirmasi sekali) atau `--silent` untuk otomatis penuh. Per-user tanpa admin (`%LOCALAPPDATA%\Programs\AuroraAudio`), shortcut Start Menu/Desktop, entri Uninstall HKCU, uninstaller; pendaftaran APO hanya opsional + konfirmasi eksplisit |

## 📸 Screenshot

Koleksi lengkap 20 PNG (10 halaman × 2 tema) ada di [`artifacts/screenshots`](artifacts/screenshots).

| Equalizer (terang — target desain) | Dashboard (gelap) |
|---|---|
| ![Equalizer light](artifacts/screenshots/equalizer-light.png) | ![Dashboard dark](artifacts/screenshots/dashboard-dark.png) |

| Devices (terang) | Diagnostics (gelap) |
|---|---|
| ![Devices light](artifacts/screenshots/devices-light.png) | ![Diagnostics dark](artifacts/screenshots/diagnostics-dark.png) |

## 🚀 Memulai Cepat

### Dari paket rilis (GitHub Releases)

Unduh dari halaman **[Releases](https://github.com/maulanaihsan521/Aurora-Audio/releases/latest)**:

| Berkas | Isi |
|---|---|
| **`AuroraAudio-1.0.0-win-x64-Setup.exe`** | **Installer single-file (disarankan)** — payload self-contained tertanam, langsung jalankan tanpa ekstrak |
| `AuroraAudio-1.0.0-win-x64-setup.zip` | Bundel ZIP: installer single-file + folder `payload` + checksum (untuk arsip/offline) |
| `AuroraAudio-1.0.0-win-x64-portable.zip` | Folder aplikasi self-contained saja (tanpa instalasi) |
| `SHA256SUMS.txt` | Checksum SHA-256 seluruh berkas rilis |

1. Unduh **`AuroraAudio-1.0.0-win-x64-Setup.exe`** (cukup satu file, tanpa mengekstrak apa pun).
2. Klik dua kali file tersebut → tekan Enter untuk konfirmasi → aplikasi terpasang otomatis di
   `%LOCALAPPDATA%\Programs\AuroraAudio` beserta shortcut Start Menu/Desktop.
   Untuk instalasi otomatis penuh tanpa pertanyaan: `AuroraAudio-1.0.0-win-x64-Setup.exe --silent`
   (APO tidak pernah didaftarkan tanpa `--with-apo --confirm-apo` + hak admin).
3. Jalankan **Aurora Audio Professional** dari Start Menu / Desktop.
4. Uninstall lewat **Settings → Apps** atau `"%LOCALAPPDATA%\Programs\AuroraAudio\AuroraAudio.Setup.exe" --uninstall`.

> Installer berjalan di Windows 10/11 x64 **tanpa perlu .NET terpasang** (payload + runtime tertanam)
> dan tidak memerlukan hak admin. Opsi lain: `--help`, `--dir <folder>`, `--no-desktop-shortcut`,
> `--dry-run`, `--uninstall [--remove-data] [--silent]`.

> Paket rilis **belum ditandatangani digital**, jadi Windows SmartScreen dapat menampilkan peringatan
> "Windows protected your PC" — pilih *More info → Run anyway* hanya jika Anda memercayai sumbernya.
> Alternatif tanpa instalasi: ekstrak `-portable.zip` lalu jalankan `AuroraAudio.exe`.

### Dari source

```powershell
git clone https://github.com/maulanaihsan521/Aurora-Audio.git
cd Aurora-Audio
# Butuh .NET SDK 8 + MSVC Build Tools + CMake untuk native
scripts\build_native.cmd
dotnet build AuroraAudio.sln -c Debug -v q -nologo
dotnet src\desktop\AuroraAudio.App\bin\Debug\net8.0-windows\AuroraAudio.dll
```

> Di repo pengembangan ini, SDK .NET 8 tersedia lokal di `.tools\dotnet\dotnet.exe` (tidak di-commit;
> folder `.tools/` diabaikan Git). Ganti `dotnet` dengan path tersebut bila tidak ada SDK global.

> Build native: jalankan `scripts\build_native.cmd` (CMake + Ninja + MSVC Build Tools).
> Detail lengkap ada di [`docs/BUILD.md`](docs/BUILD.md).

## 🧰 Opsi Baris Perintah

| Opsi | Fungsi |
|---|---|
| `--minimized` | Mulai dalam keadaan minimized (dipakai entri startup Windows) |
| `--page <key>` | Buka halaman awal: `dashboard`, `equalizer`, `parametric`, `effects`, `headphone`, `devices`, `presets`, `diagnostics`, `settings`, `about` |
| `--db <path>` | Gunakan file SQLite eksplisit (portabel/pengujian) |
| `--screenshot <dir> --pages a,b\|all --theme light\|dark` | Render halaman secara off-screen pada 1672×941 ke `<dir>\{page}-{theme}.png` |
| `--width <px>` `--height <px>` | Ukuran off-screen kustom untuk `--screenshot` (820–5000 × 600–3500; mis. 1150×700 untuk uji tata letak sempit) |

## 🧪 Pengujian

| Suite | Jumlah | Lokasi |
|---|---|---|
| .NET xUnit | **96 lulus** (termasuk 7 uji `MetricStripLayout`) | `tests\AuroraAudio.Tests` |
| Native `dsp_tests.exe` | **95 checks, 0 failures** | `artifacts\build\native\tests\` |
| Native `device_tests.exe` | **31 checks, 0 failures** | idem (butuh `AuroraAudioNative.dll` di direktori kerja) |
| Native `apo_tests.exe` | **41 checks, 0 failures** | idem (butuh `AuroraAudioAPO.dll`, tanpa registry) |
| Uji sinyal live | **Terverifikasi** | Multi-tone 100 Hz/1 kHz/4 kHz/10 kHz via loopback → `artifacts\qa\live-shots\dashboard-light.png` |
| Performa (payload Release, 8 dtk) | **Terukur** | Dashboard 24,8–33,5% one-core (sebelum optimasi 57,9–58,2%); halaman statis 10–17% one-core |
| Installer single-file | **Terverifikasi (sandbox)** | EXE 97,2 MB di folder terisolasi (tanpa `payload`/`.NET`) → ekstrak tertanam → instal 263 file → aplikasi live (window 1520×848, DB, exit 0) → uninstall/self-uninstall bersih |

```powershell
.\.tools\dotnet\dotnet.exe test tests\AuroraAudio.Tests\AuroraAudio.Tests.csproj -c Debug --nologo
```

## 📁 Struktur Singkat

```text
AuroraAudio.sln
src/
  desktop/   Core · Infrastructure · Services · ViewModels · Views · App  (WPF .NET 8)
  native/    DSP · Analyzer · AudioEngine · DeviceDetection · NativeBridge · APO  (C++20)
  installer/ AuroraAudio.Setup  (installer/uninstaller per-user)
tests/       AuroraAudio.Tests  (xUnit)
assets/      logo, ikon, font Inter
database/    schema.sql (referensi skema SQLite)
design/      gambar referensi desain
docs/        ARCHITECTURE · BUILD · APO_SETUP · TROUBLESHOOTING · CHANGELOG
scripts/     build_native.cmd · package.ps1
artifacts/   screenshots · (native, build, release, QA diabaikan Git)
LICENSE      lisensi MIT
```

## 📚 Dokumentasi

- [`ENVIRONMENT_REPORT.md`](ENVIRONMENT_REPORT.md) — audit mesin, toolchain, hasil verifikasi, risiko
- [`PROJECT_PLAN.md`](PROJECT_PLAN.md) — roadmap 12 fase & matriks penerimaan
- [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md) — arsitektur managed/native, alur audio, DSP, SQLite
- [`docs/BUILD.md`](docs/BUILD.md) — cara build, uji, screenshot, packaging
- [`docs/APO_SETUP.md`](docs/APO_SETUP.md) — status APO, prosedur pendaftaran opsional, rollback
- [`docs/TROUBLESHOOTING.md`](docs/TROUBLESHOOTING.md) — masalah umum dan solusinya
- [`docs/CHANGELOG.md`](docs/CHANGELOG.md) — riwayat versi 1.0.0

## ⚠️ Keterbatasan yang Diketahui

1. Monitor loopback tidak mengubah output sistem; efek hanya terdengar pada jalur monitor/analyzer sampai APO aktif.
2. Aktivasi APO system-wide **belum diuji pada endpoint nyata**; jangan mengandalkan APO sebagai fitur siap-pakai.
3. Latency streaming tidak tersedia pada mode shared WASAPI.
4. Aplikasi belum ditandatangani secara digital (SmartScreen dapat menampilkan peringatan saat menjalankan paket rilis).
5. Instalasi di mesin bersih tanpa .NET belum diuji; paket sudah self-contained (`win-x64`).

## 📄 Lisensi & Kredit

Proyek ini **open source** di bawah **[MIT License](LICENSE)** — bebas dipakai, diubah, dan
didistribusikan dengan tetap menyertakan hak cipta & izin. Kode sumber:
<https://github.com/maulanaihsan521/Aurora-Audio>.

Font **Inter** oleh Rasmus Andersson (SIL Open Font License, lihat `assets/fonts/Inter-LICENSE.txt`).

---

> **Lokasi repo:** pekerjaan ini berlokasi di `C:\Users\lenovo\Projects\AuroraAudio` karena folder asli
> `C:\Users\lenovo\Music\APLIKASI AURORA AUDIO` diblokir Windows Defender Controlled Folder Access
> untuk penulisan. Folder asli tidak diubah.
