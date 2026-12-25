# CHANGELOG — AURORA AUDIO PROFESSIONAL

Format mengikuti prinsip [Keep a Changelog](https://keepachangelog.com/id/1.1.0/) dan
[Semantic Versioning](https://semver.org/lang/id/).

## [1.0.0] — 2026-12-24 — Stabil

Rilis awal AURORA AUDIO PROFESSIONAL untuk Windows 10/11 x64.

### Ditambahkan

- **UI WPF (.NET 8, MVVM)** dengan 10 halaman: Dashboard, Equalizer, Parametric EQ, Effects,
  Headphone, Devices, Presets, Diagnostics, Settings, About.
- Desain setia referensi: palet biru muda, sidebar dengan logo Aurora sudut membulat, font Inter
  tertanam, kartu radius besar, kontrol gambar kustom (`EqChart`, `CurveChart`, `SpectrumControl`,
  `WaveBackdrop`, `IconControl`), serta **tema terang dan gelap** yang dapat diganti langsung.
- **Native C++20 (ABI v1)**:
  - `DspProcessor`: preamp, EQ grafis 10/15/31 band, EQ parametrik hingga 16 filter, koreksi
    headphone, bass/treble, stereo width/mono bass/surround, crossfeed, loudness RMS, compressor
    soft-knee, limiter + safety clamp, sanitasi NaN/Inf, metrik real-time.
  - `SpectrumAnalyzer`: FFT hingga 8192, 64 band log 20 Hz–20 kHz, snapshot seqlock.
  - `LoopbackEngine`: WASAPI shared-mode loopback endpoint render default (48 kHz/2 ch/32-bit float
    pada mesin uji).
  - `DeviceManager`: enumerasi Core Audio via COM + notifikasi `IMMNotificationClient`.
  - `AuroraAudioAPO.dll`: EFX APO opsional (CLSID `{7C2E9C4B-6A1F-4E77-9B1E-5B6D1A9F0A01}`),
    kontrak COM diuji tanpa registry.
- **SQLite** (`Microsoft.Data.Sqlite`): 10 tabel aplikasi + migrasi berversi + seed idempoten
  (12 preset pabrik, 6 profil headphone, pengaturan default).
- **12 preset pabrik**: Flat, Vocal Clarity, Bass Boost, Rock, Pop, Jazz, Classical, Electronic,
  Hip-Hop, Acoustic, Movie Night, Gaming Immersion — lengkap dengan konfigurasi parametrik/efek.
- **6 profil headphone**: Flat/Reference, Balanced (Harman-style), Warm & Smooth,
  Bright & Detailed, Bass Focus, Studio Monitor.
- **Presets**: simpan/ubah/hapus preset kustom, favorit, filter kategori, import/export JSON
  dengan validasi & *clamp* (`PresetTransfer`), preset pabrik terlindungi dari penghapusan.
- **Diagnostics**: 10 pemeriksaan nyata, ringkasan jujur (`Normal`/`Warning`/`Error`/`Not Available`),
  ekspor laporan, log aktivitas, 18 baris informasi sistem.
- **Devices**: badge role default yang spesifik (`Default Console`, `Default Comms`,
  `Default Multimedia`, kombinasi, `Default (All)`) dan label "Belum tersedia." untuk data yang hilang.
- **Settings**: tema terang/gelap, mode audio (FFT 1024/2048/4096), UI FPS 15/30, opsi mulai
  bersama Windows (konfirmasi dulu, HKCU Run), buka folder data, reset pengaturan.
- **Installer/uninstaller per-user** `AuroraAudio.Setup`:
  - **single-file self-contained dengan payload tertanam** (`AuroraAudio-1.0.0-win-x64-Setup.exe`,
    97,2 MB) sehingga dapat diunduh dan dijalankan dari folder mana pun tanpa folder `payload`;
  - instalasi tanpa admin ke `%LOCALAPPDATA%\Programs\AuroraAudio`, shortcut Start Menu/Desktop,
    entri Uninstall di HKCU, mode senyap, upgrade di tempat, `--dry-run`, `--sandbox`;
  - uninstaller aman (memeriksa folder instalasi, opsi `--remove-data`, `--remove-apo`);
  - pendaftaran APO hanya lewat `--with-apo` + konfirmasi eksplisit, dengan backup JSON dan rollback.
- **CLI aplikasi**: `--minimized`, `--page`, `--db`, `--screenshot <dir>` + `--pages` + `--theme` +
  `--width`/`--height` (ukuran off-screen kustom).
- **Dokumentasi**: `README.md`, `ENVIRONMENT_REPORT.md`, `PROJECT_PLAN.md`, `SECURITY.md`,
  `docs/ARCHITECTURE.md`, `docs/BUILD.md`, `docs/APO_SETUP.md`, `docs/TROUBLESHOOTING.md`,
  `docs/CHANGELOG.md`, `database/schema.sql`.
- **QA otomatis**: 96 uji xUnit, 167 check native (95 DSP + 31 device live + 41 APO), 20 screenshot.
- **Lisensi & repositori publik**: MIT License (`LICENSE`), sumber di
  <https://github.com/maulanaihsan521/Aurora-Audio>, paket rilis di GitHub Releases; `SECURITY.md`
  (pelaporan kerentanan lewat GitHub Security Advisories); deskripsi & topik repositori terisi;
  tag `v1.0.0` selaras dengan sumber installer single-file; README dirapikan untuk pembaca publik
  (catatan checksum, tautan keamanan, tanpa rujukan artefak QA lokal).
- **Bukti uji sinyal live**: multi-tone 100 Hz / 1 kHz / 4 kHz / 10 kHz diputar ke endpoint default;
  loopback → DSP → analyzer mendeteksi 4 peak sesuai frekuensi, `Peak -4.6 dBFS`,
  `RMS -12.6 dBFS`, 0 clipped, shared parameter block `Normal` (`artifacts\qa\live-shots`).

### Diperbaiki (selama pengembangan 1.0.0)

- Pembersihan NUL pada string JSON perangkat native (`AuroraAudioNative.dll`).
- `Preset.ToString()` mengembalikan nama preset.
- Polling snapshot engine menunggu sample rate tersedia sebelum menampilkan data.
- Kurva respons EQ grafis dihitung dari koefisien biquad yang sama dengan engine dan hanya
  mencakup bagian grafis (tanpa preamp/parametrik/headphone/efek).
- Urutan daftar perangkat dan badge default role yang tidak ambigu.
- Refresh status APO setelah pembukaan shared block.
- Tema gelap: `ScreenshotRunner` memaksakan tema CLI setelah inisialisasi; logo sidebar diberi
  klip sudut membulat; baris Informasi Sistem dan log Diagnostics tidak lagi terpotong.
- **Refactor** `PresetTransfer` dan `DspState.Clone`/`CopyPresetFieldsFrom` agar aman terhadap null.
- **Shared parameter block**: kode managed sebelumnya menganggap nilai balik `S_OK` (0) dari
  `aurora_shared_open`/`aurora_shared_publish` sebagai gagal, sehingga blok tidak pernah
  dipublikasikan. Diperbaiki menjadi `== 0`; kini `ApplyParams` membuka dan mempublikasikan
  parameter, dan Diagnostics menampilkan **Shared Parameter Block: Normal** saat monitor berjalan.
  Ditambahkan uji regresi `ServiceRuntimeTests` (total 82 uji .NET).
- **Perintah startup Windows**: fallback path diperbaiki dari `AuroraAudio.App.exe` menjadi
  `AuroraAudio.exe`, dan saat aplikasi dijalankan lewat host `dotnet` perintah Run kini
  menyertakan path `AuroraAudio.dll` (`"dotnet.exe" "AuroraAudio.dll" --minimized`).
- **Dokumentasi Diagnostics**: jumlah pemeriksaan dikoreksi menjadi 10 (termasuk SQLite, layanan
  audio Windows, koreksi headphone, dan pelaporan latency).

### Review stabilitas, performa & tipografi (iterasi 24 Des 2026)

- **Urutan analyzer native diperbaiki**: `LoopbackEngine` kini memberi `SpectrumAnalyzer` sampel
  loopback mentah **sebelum** `DspProcessor::Process` (in-place). Peak/RMS/64 band analyzer =
  level **input pra-DSP**; metrik `DspProcessor` = **output pasca-DSP**. Uji live `device_tests`
  "pending params" kini benar-benar membuktikan EQ +12 dB @ 1 kHz mencapai thread capture
  (gain terukur +12,1…+14,0 dB); check `device_tests` naik 26 → 31 (total native 167).
- **Lifecycle & thread-safety**: `AudioEngineService` (lock polling/sampel, CPU 2 Hz dengan
  `Process` ter-cache, nama perangkat UTF-8 dibandingkan via byte mentah, start gagal terdeteksi
  dan dihentikan), `DeviceService` (refresh single-flight, gate handle native, dispose aman,
  event setelah dispose diabaikan), `DashboardViewModel`/`MainViewModel` (halaman non-aktif nol
  kerja live, koalesensi snapshot via `Interlocked`, label 5 Hz, footer compare-before-notify,
  item status diperbarui in-place), `SpectrumControl` (kuas/pena/gradien di-cache, di-freeze,
  dibangun ulang saat tema berganti), `EqChart` (reset drag saat mouse capture hilang),
  `CurveChart` (penanda memakai warna aksen tema), native `PublishInfo` (nama perangkat UTF-8
  ter-cache, tanpa `WideCharToMultiByte` tiap publish).
- **Performa Dashboard**: 7 kartu live memisahkan lapisan bayangan dari lapisan konten; bayangan
  memakai 3 lapis border transparan (tanpa `DropShadowEffect`) sehingga update 30 Hz tidak
  me-rasterisasi ulang blur. Halaman statis tetap memakai `CardStyle` asli.
- **Tipografi**: `FontSize` diseragamkan ke skala bilangan bulat **11·12·13·14·15·16·17·20·22·24**
  (+28 metrik, 40 judul halaman) di 11 file XAML; teks dasar 14, subjudul halaman 22, judul kartu 20;
  tidak ada ukuran pecahan.
- **Hasil ukur (payload Release, sampel 8 detik, mesin uji 4 logical core, UI FPS 30)**:
  Dashboard 4656 ms → **2000–2750 ms** waktu CPU; **57,9–58,2% → 24,8–33,5%** one-core;
  14,5% → **6,2–8,4%** CPU ternormalisasi; working set ±145–152 MB. Halaman statis
  (Equalizer/Presets) berada di kisaran 10–17% one-core dengan variasi antar-run.
- **Regresi**: 6 uji runtime ViewModel/service + 1 uji DSP reset ditambahkan (xUnit 82 → 89 lulus);
  20 screenshot terang/gelap diregenerasi tanpa stderr.

### Review responsivitas & jendela (iterasi lanjutan 24–25 Des 2026)

- **Jendela muat di work area kecil / penskalaan 125%**: `MainWindow.FitToWorkArea()` mengecilkan
  jendela dan menempatkannya di dalam `SystemParameters.WorkArea` saat konstruksi dan `Loaded`.
  Sebelumnya pada layar 1920×1080 fisik @125% (work area WPF 1536×864 DIP) jendela mengecil ke
  1520×848 tetapi tetap di posisi pusat lama sehingga title bar dan sidebar terpotong; kini
  `GetWindowRect` terverifikasi `(8,8)–(1528,856)` dan screenshot layar nyata utuh.
- **Halaman dapat digulir**: konten halaman di `ShellView` dibungkus `ScrollViewer` (`PageScroll`)
  dengan `MinHeight` = `ViewportHeight` — tetap mengisi layar referensi, dan dapat digulir pada
  tinggi jendela lebih kecil (1150×700, 1366×728).
- **Footer status bar responsif**: grid 3 kolom (`Auto/*/Auto`), teks kiri berelipsis sehingga tidak
  tumpang-tindih dengan blok "Monitor aktif"/CPU sampai lebar 1150.
- **Dashboard responsif**: header hero menjadi grid 3 kolom (pill sample rate berelipsis, judul
  berelipsis), header Spectrum Analyzer 3 kolom dengan subjudul berelipsis; baris 4 metrik memakai
  `MetricStripPanel` + `MetricStripLayout` (satu baris membagi lebar ekstra secara merata, membungkus
  ke baris baru saat sempit); detail status membungkus; padding kartu dirapatkan agar Dashboard muat
  1520×848 tanpa scrollbar dan "Belum tersedia." tidak terpotong di 1150.
- **Halaman statis**: header Parametric EQ 3 kolom (subjudul berelipsis); kotak pencarian Presets
  menyusut 140–318 px (`SearchSlot_SizeChanged`) sehingga tombol aksi tidak tertindih dan ringkasan
  "Aktif" membungkus rapi; judul produk dan judul kartu About membungkus sehingga batas bawah kartu
  tidak terpotong pada 1150.
- **QA visual**: opsi `--width <px>` / `--height <px>` pada mode `--screenshot` (820–5000 × 600–3500);
  dirender dan direview pada 1672×941, 1520×848, 1366×728, 1150×700 (terang & gelap). 7 uji
  `MetricStripLayoutTests` ditambahkan (xUnit 89 → 96 lulus); build Debug 0 warning/0 error; native
  167 check tetap lulus; 20 screenshot referensi 1672×941 diregenerasi; instalasi sandbox final
  (install → live → uninstall) lulus; paket rilis akhir diperbarui.

### Installer single-file dengan payload tertanam (25 Des 2026)

- **Installer standalone untuk publikasi**: `scripts\package.ps1` membuat arsip payload
  (`artifacts\build\AuroraAudio.Payload.zip`, 63,7 MB) lalu menanamkannya sebagai `EmbeddedResource`
  (`AuroraAudio.Payload.zip`) di `AuroraAudio.Setup.exe`. Hasilnya satu file
  **`artifacts\AuroraAudio-1.0.0-win-x64-Setup.exe` (97,2 MB)** yang dapat diunduh dan dijalankan
  langsung dari folder mana pun — tanpa mengekstrak ZIP, tanpa folder `payload` di sampingnya, dan
  tanpa .NET terpasang (runtime + payload self-contained).
- **Ekstraksi & pembersihan**: installer mendeteksi payload tertanam, mengekstraknya ke
  `%TEMP%\AuroraAudioSetup\payload-<guid>`, memvalidasi file wajib, menyalin 263 file (246,4 MB
  termasuk salinan installer untuk uninstaller), lalu menghapus folder sementara di blok `finally`
  (terverifikasi 0 folder tersisa). Payload eksternal `.\payload` / `--source` tetap didukung.
- **Mode otomatis & ramah klik dua kali**: `--silent` berjalan otomatis penuh tanpa pertanyaan (APO
  tetap tidak didaftarkan); klik dua kali menampilkan rencana + konfirmasi sekali, lalu menahan
  jendela dengan "Tekan Enter untuk menutup" (via `GetConsoleProcessList`; tidak aktif saat
  `--silent` atau input/output dialihkan).
- **Uninstall**: `InstallSource` diisi `embedded` untuk payload tertanam; uninstaller tetap berjalan
  dari salinan `AuroraAudio.Setup.exe` di folder instalasi (termasuk self-uninstall).
- **Verifikasi**: EXE standalone di folder terisolasi (hanya 1 file) → `--help` (exit 0),
  `--silent --sandbox` (exit 0, 3,1 dtk), mode interaktif via stdin (exit 0), aplikasi terpasang live
  (window 1520×848 di (8,8), DPI 120, DB SQLite 4096 B, exit 0), uninstall dari luar & self-uninstall
  (folder terhapus, 0 proses, 0 folder temp tersisa). Build Debug 0 warning/0 error; xUnit 96 lulus;
  native 167 check lulus.
- **Publikasi**: aset utama GitHub Release `v1.0.0` kini `AuroraAudio-1.0.0-win-x64-Setup.exe`
  (bersama `-setup.zip`, `-portable.zip`, dan `SHA256SUMS.txt`).

### Review publikasi lanjutan: CI, build portabel, signing opsional & E2E startup (25 Des 2026)

- **CI GitHub Actions** (`.github/workflows/ci.yml`): workflow `CI` pada `windows-latest` dengan
  `actions/checkout@v7` dan `actions/setup-dotnet@v6` (`8.0.x`) menjalankan build native
  (`scripts\build_native.cmd`), tes native (`scripts\test_native.ps1`), build solusi Release,
  96 uji xUnit (`--no-build`), lalu smoke packaging self-contained + installer single-file
  (`scripts\package.ps1 -SkipZip`). Pemicu: push ke `main`, tag `v*`, pull request, dan
  `workflow_dispatch`; konkurensi `cancel-in-progress`. Run `51765035030` pada commit `727e257`
  (25 Des 2026) **success** untuk seluruh langkah; badge CI ditambahkan ke README. Di runner
  headless, cek live `device_tests` dilaporkan `[skip]` tanpa menggagalkan suite.
- **Build native portabel**: `scripts\build_native.ps1` menemukan Visual Studio/Build Tools lewat
  `vswhere -products * -all -prerelease` (semua edisi, fallback path standar; override
  `AURORA_VS_DIR`, `AURORA_CMAKE`, `AURORA_NINJA`), menjalankan `vcvars64` + CMake Ninja Release
  lewat file batch sementara, membangun `AuroraAudioNative.dll`, `AuroraAudioAPO.dll`, dan ketiga
  executable tes, lalu menyalin DLL ke `artifacts\native\win-x64`. `scripts\build_native.cmd` kini
  pembungkus tipis. Terverifikasi `-Clean` di mesin ini (Build Tools 2022) dan di runner CI
  (VS 2026 Enterprise). Skrip baru `scripts\test_native.ps1` menjalankan ketiga suite native
  dengan working directory benar dan exit 0 hanya bila semuanya lulus.
- **Tes native diperluas & distabilkan**:
  - `apo_tests` 41 → **47 check**: nama mapping shared-parameter dapat di-override lewat
    `AURORA_SHARED_PARAMS_NAME` (dipakai `apo_tests` dengan nama unik `...test-<pid>` agar tidak
    membaca/menimpa blok `Local\AuroraAudio.SharedParams.v1` milik aplikasi yang sedang berjalan),
    ditambah 6 check seqlock: mapping unik dibuat/dipetakan, APO membuat instance, lock, menerapkan
    preamp −12 dB dari blok, dan membaca ulang setelah sequence berubah (flat).
  - `device_tests`: cek live loopback/playback di-`[skip]` secara jujur bila tidak ada endpoint
    render default (mis. runner CI); uji pending-params menunggu ± 900 ms agar window analyzer
    terisi penuh sebelum mengukur RMS (gain EQ +12 dB terukur stabil +12,15…+12,16 dB, bukan lagi
    terdistorsi onset). Total check native **173** (95 DSP + 31 device + 47 APO).
- **Hook penandatanganan Authenticode opsional** di `scripts\package.ps1`: resolusi .NET SDK
  (`AURORA_DOTNET` → `.tools\dotnet\dotnet.exe` → `PATH`) dan opsi `-SignPfx`/`AURORA_SIGN_PFX`
  (+`AURORA_SIGN_PFX_PASSWORD`), `-SignThumbprint`/`AURORA_SIGN_THUMBPRINT`, `-TimestampUrl`
  (default `http://timestamp.digicert.com`). Bila aktif, `signtool.exe` (Windows Kits/Signing Tools)
  menandatangani `payload\AuroraAudio.exe` sebelum arsip payload dan `AuroraAudio.Setup.exe`
  setelah publish, lalu memverifikasi `Get-AuthenticodeSignature`. Diuji dengan sertifikat
  self-signed sementara: kedua EXE bertanda tangan (status `UnknownError` karena root belum
  dipercaya — diharapkan), sandbox install 264 file exit 0 dan `AuroraAudio.exe` terpasang bertanda
  tangan dengan hash sama dengan payload, sandbox uninstall bersih; sertifikat/PFX uji dihapus dan
  paket publik tetap **tidak ditandatangani** (SmartScreen warning tetap berlaku).
- **Aksesibilitas Settings**: toggle "Mulai Otomatis saat Windows Masuk" diberi
  `AutomationProperties.Name="Mulai otomatis saat Windows masuk"` sehingga dapat ditemukan andal
  oleh UI Automation.
- **E2E "Mulai otomatis saat Windows masuk"** (aplikasi terpasang, UI Automation): toggle ON →
  dialog konfirmasi ditekan "Lanjutkan" → `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`
  berisi `AuroraAudioProfessional` = `"…\AuroraAudio.exe" --minimized` dan SQLite
  `app_settings.start_with_windows=true`; perintah Run dijalankan langsung → proses hidup dengan
  jendela **minimized** dan database terbuka; toggle OFF → nilai Run dihapus dan
  `start_with_windows=false`. Status akhir mesin: OFF.
- **Kebersihan temp installer**: setelah ekstraksi payload tertanam, installer kini menghapus
  `payload-<guid>` **dan** folder induk kosong `%TEMP%\AuroraAudioSetup` (sebelumnya folder induk
  kosong tersisa). Diverifikasi setelah instalasi sandbox: tidak ada folder `AuroraAudioSetup` /
  `payload-*` yang tertinggal di `%TEMP%`.
- **Paket final & dokumentasi**: `README.md`, `docs\BUILD.md`, `docs\APO_SETUP.md`,
  `docs\ARCHITECTURE.md`, `docs\TROUBLESHOOTING.md`, `docs\CHANGELOG.md`, `PROJECT_PLAN.md`, dan
  `ENVIRONMENT_REPORT.md` diperbarui (CI, build portabel, signing opsional, 173 check native);
  paket rilis final dibangun ulang tanpa tanda tangan dan diunggah ulang ke GitHub Releases dengan
  checksum baru di `SHA256SUMS.txt` (ukuran ± 97 MB).

### Diketahui / Belum Terverifikasi

- **APO system-wide belum terdaftar dan belum diuji pada endpoint nyata**; UI menampilkan
  `Not Available` / `Registered (not verified)`.
- **Latency streaming tidak tersedia** pada WASAPI shared mode (ditampilkan "Belum tersedia.",
  Diagnostics = `Warning`).
- Shared parameter block dibuka & dipublikasikan oleh aplikasi (Diagnostics `Normal`); pembacaan
  oleh `AuroraAudioAPO.dll` di dalam `audiodg.exe` lintas sesi belum diuji.
- Monitor loopback tidak mengubah output yang terdengar; hanya memproses jalur monitor/analyzer.
- CPU Usage adalah persentase CPU proses ternormalisasi, bukan beban DSP native murni.
- Loudness berbasis RMS, bukan LUFS.
- Aplikasi belum ditandatangani digital (SmartScreen dapat menampilkan peringatan); hook signing
  Authenticode opsional tersedia di `scripts\package.ps1` dan telah diuji dengan sertifikat
  self-signed, tetapi rilis publik belum memakai sertifikat tepercaya. Instalasi di mesin bersih
  tanpa .NET belum diuji manual (installer self-contained sudah diuji di folder terisolasi + CI).
- Pengujian dilakukan pada satu mesin (Windows 11 Home build 26300, Ryzen 3 4300U, Realtek audio)
  dan runner GitHub Actions `windows-latest` (Windows Server 2025) untuk build + unit/contract test.

### Catatan Lingkungan

- Pengembangan dan build akhir dilakukan di `C:\Users\lenovo\Projects\AuroraAudio` karena folder
  asli `C:\Users\lenovo\Music\APLIKASI AURORA AUDIO` diblokir Windows Defender Controlled Folder
  Access untuk penulisan. Folder asli tidak dimodifikasi.
