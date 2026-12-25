# ARSITEKTUR — AURORA AUDIO PROFESSIONAL v1.0.0

Dokumen ini menjelaskan struktur aplikasi, alur sinyal audio, batasan real-time, persistensi,
dan strategi pengujian. Semua nama file dan angka sesuai implementasi di repositori.

## 1. Gambaran Besar

```text
┌────────────────────────────────────────────────────────────────────────────┐
│                          AuroraAudio.App (WPF, WinExe)                     │
│  Composition root · CLI (--page/--db/--screenshot) · ScreenshotRunner      │
└───────────────┬───────────────────────────────┬────────────────────────────┘
                │                               │
        ┌───────▼────────┐              ┌───────▼────────┐
        │ AuroraAudio.   │              │ AuroraAudio.   │
        │ ViewModels     │◄────────────►│ Views (WPF)    │
        │ (MVVM)         │              │ XAML + kontrol │
        └───────┬────────┘              │ gambar kustom  │
                │                       └────────────────┘
        ┌───────▼────────┐
        │ AuroraAudio.   │  AudioSession · AudioEngineService · DeviceService
        │ Services       │  DiagnosticService · ApoStatusService · LogService
        └───┬────────┬───┘  StartupRegistrationService
            │        │
┌───────────▼──┐  ┌──▼──────────────────┐
│ AuroraAudio. │  │ P/Invoke (ABI v1)   │
│ Infrastructure│ │ AuroraAudioNative.dll│
│ SQLite store │  └──┬──────────────────┘
└───────┬──────┘     │
        │      ┌─────▼────────────────────────────────────────────────────┐
        ▼      │  Native C++20 (src\native)                                 │
   aurora.db   │  NativeBridge · AudioEngine · DSP · Analyzer ·             │
   (SQLite)    │  DeviceDetection · APO (AuroraAudioAPO.dll, opsional)      │
               └────────────────────────────────────────────────────────────┘
```

**Arah dependensi:** `App → Views → ViewModels → Services → Infrastructure → Core`.
`Core` tidak mereferensikan proyek lain dan memuat kontrak, model, pemetaan DSP, serta P/Invoke.
`AuroraAudio.Setup` hanya mereferensikan `Core` (untuk konstanta versi/CLSID).

## 2. Proyek .NET

| Proyek | Tanggung jawab | Dependensi kunci |
|---|---|---|
| `AuroraAudio.Core` | Model (`DspState`, `Preset`, `AudioDevice`, `AppSettings`, …), kontrak (`IPresetStore`, `IAudioEngineService`, `IDeviceService`, `IUserDialogService`), `BuiltInPresets`, `HeadphoneProfiles`, `DspMapper`, `DspResponse`, `PresetTransfer`, P/Invoke `NativeMethods` + struct `AuroraNativeTypes` | — |
| `AuroraAudio.Infrastructure` | `SqlitePresetStore` (schema, migrasi, seed, CRUD, log, diagnostik, snapshot, sesi) | `Microsoft.Data.Sqlite 8.0.11`, Core |
| `AuroraAudio.Services` | `AudioEngineService`, `DeviceService`, `AudioSession` (orkestrasi state), `DiagnosticService`, `ApoStatusService`, `LogService`, `StartupRegistrationService` | Core, Infrastructure |
| `AuroraAudio.ViewModels` | `MainViewModel` + 10 ViewModel halaman, `RelayCommand`/`AsyncRelayCommand`, `PageViewModelBase` | Core, Services |
| `AuroraAudio.Views` | `ShellView`, 10 halaman XAML, kontrol kustom `EqChart`/`CurveChart`/`SpectrumControl`/`WaveBackdrop`/`IconControl`/`MetricStripPanel`, `ThemeManager`, resource tema Terang/Gelap, font Inter tertanam | Core (termasuk `Layout/MetricStripLayout`), ViewModels |
| `AuroraAudio.App` | Entry point, wiring DI manual, opsi CLI (`--width`/`--height` untuk screenshot), `ScreenshotRunner`, `WpfUserDialogService`, manifest, ikon | Semua proyek desktop |
| `AuroraAudio.Setup` | Installer/uninstaller per-user single-file (konsol self-contained; payload tertanam sebagai `EmbeddedResource` `AuroraAudio.Payload.zip`, diekstrak ke folder sementara saat instalasi lalu dihapus) | Core |
| `AuroraAudio.Tests` | Uji xUnit (`net8.0-windows`) | Core, Infrastructure, Services, ViewModels |

## 3. Modul Native C++20

Build dengan CMake + Ninja + MSVC, C++20 (`/W3 /permissive- /utf-8 /EHsc`), output ke
`artifacts\native\win-x64`.

| Modul | Output | Isi |
|---|---|---|
| `AuroraAudio.DSP` | bagian `AuroraAudioNative.dll` | `Biquad` (RBJ cookbook), `DspProcessor`: preamp, EQ grafis 10/15/31 band, EQ parametrik ≤16 filter, koreksi headphone ≤16 filter, bass/treble, stereo width/mono bass/surround, crossfeed, loudness RMS, compressor soft-knee, limiter + safety clamp, sanitasi NaN/Inf, metrik atomik, `ResponseDb()` untuk kurva UI |
| `AuroraAudio.Analyzer` | idem | `Fft` radix-2 (maks 8192) + `SpectrumAnalyzer`: window, smoothing, **64 band log** 20 Hz–20 kHz, publikasi snapshot dengan seqlock |
| `AuroraAudio.AudioEngine` | idem | `LoopbackEngine`: WASAPI shared-mode loopback pada endpoint render default, konversi ke float32 interleaved, analyzer menerima sampel **mentah pra-DSP**, DSP in-place, period/format info, nama perangkat UTF-8 ter-cache |
| `AuroraAudio.DeviceDetection` | idem | `DeviceManager`: COM `IMMDeviceEnumerator` + `IMMNotificationClient`, enumerasi output/input, role default, JSON |
| `AuroraAudio.NativeBridge` | `AuroraAudioNative.dll` | Implementasi C ABI `aurora_*` (lihat `src\native\common\aurora_api.h`), self-test, shared memory parameter |
| `AuroraAudio.APO` | `AuroraAudioAPO.dll` | COM in-proc EFX APO: `IAudioProcessingObject`, `IAudioProcessingObjectConfiguration`, `IAudioProcessingObjectRT`, `IAudioSystemEffects`, `IAudioSystemEffects2`; `DllGetClassObject`/`DllCanUnloadNow`; CLSID `{7C2E9C4B-6A1F-4E77-9B1E-5B6D1A9F0A01}` |

### ABI v1

- Header bersama: `src\native\common\aurora_api.h`; cermin C#: `AuroraAudio.Core/Native/AuroraNativeTypes.cs`.
- Fungsi utama: `aurora_abi_version`, `aurora_selftest`, `aurora_dsp_*`, `aurora_engine_*`,
  `aurora_devices_*`, `aurora_shared_open/publish/close`.
- String perangkat dikembalikan sebagai JSON UTF-8; buffer milik pemanggil. Nilai balik
  `aurora_devices_get_json` menyertakan terminator NUL sehingga sisi .NET memangkasnya.
- Konstanta: `AURORA_MAX_FILTERS=16`, `AURORA_MAX_GRAPHIC_BANDS=31`, `AURORA_MAX_CHANNELS=16`,
  `AURORA_ANALYZER_BINS=64`, `AURORA_FFT_MAX=8192`, `AURORA_DEVICE_JSON_MAX=65536`.

## 4. Alur Sinyal

```text
Default render endpoint (mis. Speakers Realtek)
   │  WASAPI shared-mode loopback (IAudioClient + IAudioCaptureClient)
   ▼
LoopbackEngine (thread capture khusus)
   │  konversi PCM/float → float32 interleaved (≤16 ch)
   ├─► SpectrumAnalyzer::Push (sampel mentah PRA-DSP) → FFT → 64 band dB → snapshot seqlock
   ▼
DspProcessor::Process  ── urutan nyata dalam satu frame (in-place):
   1. Preamp + Graphic EQ + Parametric EQ + Headphone correction + Bass/Treble
   2. Stereo width / mono bass / surround virtualizer (2 kanal pertama)
   3. Crossfeed (delay + low-pass bleed)
   4. Loudness berbasis RMS (bukan LUFS)
   5. Compressor (channel-linked, soft knee)
   6. Peak limiter + safety clamp; sanitasi NaN/Inf; akumulasi metrik
   │
   ├─► metrik DSP (output PASCA-DSP: peak dB, RMS dB, limiter, frames, clipped, non-finite)
   ▼
AudioEngineService (polling Periodik 33 ms via native getter; CPU proses diukur 2 Hz)
   │  UpdateSnapshot (koalesensi Interlocked) → event SnapshotUpdated
   ▼
AudioSession → ViewModels (Dashboard, Equalizer, Diagnostics, footer)
```

**Pre-DSP vs pasca-DSP:** `SpectrumAnalyzer` (Peak/RMS/64 band) adalah level **input mentah**
loopback sebelum DSP; `DspMetrics` adalah level **output** setelah DSP. Karena itu uji live
"pending params" dapat membandingkan RMS analyzer (input) dengan RMS DSP (output) untuk
membuktikan EQ +12 dB @ 1 kHz benar-benar diterapkan di thread capture.

**Penting:** jalur di atas adalah **monitor**. Sampel hasil DSP tidak dikirim kembali ke endpoint
output; yang terdengar pengguna tetap mix asli Windows. Pemrosesan yang terdengar system-wide
adalah tanggung jawab APO.

### Threading & real-time

- Thread audio (loopback/APO) hanya memanggil `Process`, `Push`, dan pembacaan state atomik.
  Tidak ada `new/malloc`, file/jaringan I/O, logging, UI, database, atau `std::mutex::lock()` yang bisa memblokir.
- Perubahan parameter dari thread kontrol diproses di `DspProcessor::SetParams` (pre-desain koefisien
  biquad di luar jalur audio). Thread audio memakai `try_lock`; bila sibuk, blok tersebut memakai
  koefisien sebelumnya.
- Polling UI berjalan di `Task.Run` dengan `PeriodicTimer` 33 ms; Service mengumpulkan snapshot
  native di bawah lock sampel dan `DashboardViewModel` mengoalesensi update lewat `Interlocked`
  sebelum memposting satu update ke `SynchronizationContext` UI.
- `DashboardViewModel.IsActive` diatur oleh `MainViewModel.NavigateTo`: halaman Dashboard yang
  tidak aktif tidak memproses snapshot (nol kerja live). Saat aktif, label teks diperbarui ±5 Hz,
  sedangkan spektrum mengikuti `UiFps` (15/30). `MainViewModel` memakai compare-before-notify dan
  throttle ±180 ms untuk status footer.
- `AudioEngineService` mengukur CPU proses tiap 2 Hz (bukan tiap snapshot) dan membandingkan nama
  perangkat UTF-8 dengan byte mentah sebelum memicu notifikasi.

### Pemetaan DSP (`DspMapper`)

`DspState` di C# dipetakan field-per-field ke `AuroraDspParams` (POD). Nilai di-*clamp* sesuai
batas UI: preamp −12…+12 dB (engine mengizinkan ±24), gain grafis −12…+12 dB, frekuensi/ Q/ rasio
efek dijaga pada rentang aman. `DspResponse` memanggil `DspProcessor::ResponseDb` agar kurva di UI
berasal dari koefisien filter yang sama dengan audio.

## 5. Persistensi (SQLite)

- Lokasi default: `%LOCALAPPDATA%\AuroraAudio\aurora.db`; dapat diganti via `--db`.
- Mode WAL, foreign keys aktif, akses diserialisasi `SemaphoreSlim` di `SqlitePresetStore`.
- Migrasi berversi di `schema_migrations` (saat ini versi 1 `core-schema`).
- **10 tabel aplikasi:**

| Tabel | Kegunaan |
|---|---|
| `schema_migrations` | Versi skema yang sudah diterapkan |
| `app_settings` | Key/value pengaturan aplikasi (`theme`, `audio_mode`, `fft_size`, `last_preset_id`, …) |
| `presets` | 12 preset pabrik + preset kustom; parameter DSP disimpan sebagai `params_json` |
| `eq_snapshots` | Riwayat snapshot EQ (dipangkas 100 terbaru) |
| `devices` | Cache perangkat terakhir terlihat |
| `device_events` | Riwayat penambahan/penghapusan/perubahan endpoint |
| `logs` | Log aplikasi (Engine, Devices, App, Settings, …) |
| `diagnostics` | Hasil pemeriksaan diagnostik terakhir (per check + ringkasan) |
| `headphone_profiles` | 6 profil koreksi headphone pabrik |
| `audio_sessions` | Catatan sesi audio (waktu, perangkat, sample rate, kanal, error) |

- Seed idempoten: preset pabrik hanya ditambahkan jika belum ada (modifikasi pengguna tidak ditimpa);
  profil headphone di-upsert; pengaturan default memakai `INSERT OR IGNORE` sehingga nilai pengguna aman.
- Default seed: tema `light`, bahasa `id`, mode `Hi-Res Quality`, FFT `4096`, UI 30 FPS,
  headphone `balanced` aktif, preset terakhir `factory-vocal-clarity`.
- Preset pabrik tidak dapat dihapus (`DeleteAsync` mengabaikan `is_factory=1`).

## 6. Import/Export Preset (`PresetTransfer`)

- Format: satu objek preset, array mentah, atau `{ "presets": [...] }`; case-insensitive, menerima
  PascalCase maupun camelCase (tidak peka huruf).
- `NormalizeState` meng-*clamp* seluruh slider, membatasi jumlah filter (≤16) dan band grafis
  (10/15/31), menyanitasi tipe filter/frekuensi/gain/Q, menolak NaN, dan **menghapus koreksi
  headphone hasil impor** (koreksi headphone bukan bagian preset).
- `EnsureUserId` mempertahankan ID `user-*` yang tidak bertabrakan dan mengganti ID pabrik/duplikat.
- `SanitizeFileName` membersihkan nama file ekspor.

## 7. APO (Opsional, Belum Terverifikasi)

- `AuroraAudioAPO.dll` adalah EFX APO float32 1:1 frame; mendukung 8–384 kHz, 1–16 kanal.
- `GetRegistrationProperties` mengiklankan 5 antarmuka (lihat tabel modul), flag
  `FRAMESPERSECOND_MUST_MATCH | BITSPERSAMPLE_MUST_MATCH | SAMPLESPERFRAME_MUST_MATCH`.
- `LockForProcess` membuat `DspProcessor` dan mencoba membuka shared memory
  `Local\AuroraAudio.SharedParams.v1` (read-only). `APOProcess` membaca parameter terbaru secara
  non-blocking (seqlock) lalu memproses buffer; jika tidak ada shared block, parameter default
  bersifat unity/netral.
- Sisi aplikasi: `AudioEngineService` membuka blok shared yang sama dan mempublikasikan parameter
  saat `ApplyParams` dipanggil (seqlock: penulis menaikkan sequence ganjil → menulis → genap).
  Konvensi native: `aurora_shared_open`/`aurora_shared_publish` mengembalikan `S_OK` (`0`) saat
  sukses; status `SharedBlockOpen`/`ParamsPublished` di managed mengikuti konvensi ini.
- `ApoStatusService` hanya **membaca** registry (HKLM) untuk melaporkan status; tidak pernah menulis.
  Label status: `Not Available` atau `Registered (not verified)` — tidak pernah diklaim "aktif terverifikasi".
- Detail prosedur pendaftaran manual, backup, dan rollback ada di `docs/APO_SETUP.md`.

## 8. Layanan Sistem

- **DeviceService**: membuat native device manager, mem-poll JSON tiap beberapa detik dan saat event,
  memetakan ke `AudioDevice` (ID, nama, flow render/capture, format, sample rate, kanal, role default).
  `DefaultBadgeText` meringkas role: `Default Console`, `Default Comms`, `Default Multimedia`,
  kombinasi seperti `Default Console/Comms`, atau `Default (All)`.
- **DiagnosticService**: 10 pemeriksaan nyata — Native DSP Bridge, WASAPI Loopback Monitor, DSP Processor,
  Audio Endpoint Enumeration, System-Wide APO, Shared Parameter Block, SQLite Database, Windows Audio
  Services (query SCM read-only), Headphone Correction, Stream Latency Reporting. Status
  agregat `Error` > `Warning` > `Normal`; latency shared-mode yang tidak tersedia
  menghasilkan `Warning`.
- **StartupRegistrationService**: membaca/menulis HKCU `Run` hanya setelah konfirmasi pengguna di Settings.
- **LogService**: menulis ke SQLite dan meneruskan ke tampilan log.

## 9. UI & Tema

- `ShellView.xaml`: sidebar (logo Aurora, 10 item navigasi, kartu status monitor), header halaman
  dengan toggle tema, area konten `ContentControl` + `DataTemplate` per ViewModel, footer status
  (Output Device, Sample Rate, Latency, Monitor aktif, CPU Usage).
- Kontrol kustom `FrameworkElement` menggambar dengan `DrawingContext` (tanpa chart library):
  `EqChart` (kurva + 10/15/31 band + drag/scroll/reset), `CurveChart` (kurva respons parametrik/
  headphone), `SpectrumControl` (64 bin + peak hold), `WaveBackdrop`, `IconControl` (ikon vektor).
- `ThemeManager` menukar `ResourceDictionary` `Light.xaml` ↔ `Dark.xaml`; preferensi tema
  disimpan di SQLite. Logo sidebar dibungkus `Border` 206×122 dengan `Image.Clip` radius 14 agar
  sudut membulat rapi di tema gelap.
- Font Inter (Regular/Medium/SemiBold/Bold) tertanam sebagai resource; lisensi SIL OFL disertakan.
- **Skala tipografi** (`Styles.xaml`): hanya ukuran bulat **11·12·13·14·15·16·17·20·22·24**
  (+ `MetricBigStyle` 28, `PageTitleStyle` 40). Teks dasar `TextBlock` 14, `PageSubtitleStyle` 22,
  `CardTitleStyle` 20; seluruh 11 file XAML memakai skala ini tanpa ukuran pecahan.
- **Kartu live hemat GPU**: `DashboardView` memisahkan lapisan bayangan (`CardShadowStyle`, 3 lapis
  border transparan tanpa `DropShadowEffect`) dari lapisan konten (`CardChromeStyle`, tanpa efek),
  sehingga update 30 Hz tidak me-rasterisasi ulang blur. Halaman statis tetap memakai `CardStyle`
  (bayangan `DropShadowEffect` asli).
- `SpectrumControl` menyimpan cache kuas/pena/gradien yang di-*freeze* (dibangun ulang saat tema
  berganti); `EqChart` mereset drag saat mouse capture hilang; penanda `CurveChart` mengikuti
  warna aksen tema.
- `ScreenshotRunner` (mode `--screenshot`) merender `ShellView` off-screen pada ukuran 1672×941
  (atau `--width`/`--height` 820–5000 × 600–3500) untuk 10 halaman × 2 tema; tema CLI diterapkan
  **setelah** `InitializeAsync()` agar tidak tertimpa tema tersimpan.
- **Responsivitas**: `PageScroll` (`ScrollViewer`) membungkus area halaman dengan `MinHeight` =
  `ViewportHeight` (tetap mengisi layar referensi, dapat digulir saat tinggi kecil). `MetricStripPanel`
  (kontrol custom) bersama `AuroraAudio.Core.Layout.MetricStripLayout` (fungsi murni `Split`/
  `FitsSingleRow`, 7 uji xUnit) mengatur baris 4 metrik Dashboard: satu baris membagi lebar ekstra
  merata di atas lebar alami tiap sel; bila tidak muat, sel dibungkus ke baris berikutnya dan
  diratakan vertikal. `MainWindow.FitToWorkArea()` mengecilkan dan memosisikan jendela di dalam
  `SystemParameters.WorkArea` (konstruktor + `Loaded`) untuk layar kecil/125%. Footer status bar
  memakai grid `Auto/*/Auto` + elipsis; Presets menyesuaikan lebar kotak pencarian 140–318 px.

## 10. Strategi Pengujian

| Lapisan | Cakupan |
|---|---|
| `CoreDspTests` | Native ABI v1 + self-test, tabel frekuensi grafis, katalog mode audio, `Clone` dalam, `CopyPresetFieldsFrom`, reset parsial, 12 preset pabrik, 6 profil headphone, `DspResponse`/kurva, toleransi numerik |
| `PresetTransferTests` | Round-trip preset/backup, kompatibilitas PascalCase, validasi & clamp, sanitasi filter, pembersihan headphone, NaN/null, nama file, ID pengguna |
| `SqliteStoreTests` | 10 tabel, seed 12 preset + pengaturan default, idempotensi, round-trip pengaturan, CRUD preset + DSP penuh, proteksi preset pabrik, log, device events, diagnostik, snapshot, sesi, serialisasi tulis konkuren |
| `DeviceAndContractTests` | Badge default role, resolusi default endpoint, label jujur saat data kosong, `EngineSnapshot` latency, status APO tidak pernah diklaim terverifikasi, konstanta rilis |
| `ServiceRuntimeTests` | Regresi shared parameter block (S_OK = sukses → `SharedBlockOpen` & `ParamsPublished` true setelah `ApplyParams`), status APO tidak mengklaim aktif, pembentukan perintah startup Windows untuk apphost vs host `dotnet` |
| `ViewModelRuntimeTests` | Gating Dashboard non-aktif/aktif, throttle label & spektrum, pembersihan spektrum saat engine berhenti, aktivasi navigasi `MainViewModel`, keamanan `AudioEngineService` setelah dispose, refresh/ dispose konkuren `DeviceService` |
| `MetricStripLayoutTests` | 7 uji tata letak: strip kosong, semua muat satu baris + spasi, batas tepat dengan toleransi 0,01 px, pembungkusan berurutan tanpa kehilangan item, item lebih lebar dari baris mendapat baris sendiri, lebar tak terhingga, spasi negatif dianggap nol |
| Native `dsp_tests` | 95 check: biquad, EQ grafis, parametrik, headphone, efek, limiter, NaN, FFT 8192, response |
| Native `device_tests` | 31 check live: bridge, enumerasi endpoint, event, start/stop engine, pending-params DSP (+12 dB @ 1 kHz, gain terukur +12,1…+14,0 dB) |
| Native `apo_tests` | 47 check kontrak COM/APO tanpa registry: registrasi, format, pass-through unity 96 kHz, shared block, `DllCanUnloadNow`, plus 6 check seqlock shared-parameter pada mapping unik tes (`AURORA_SHARED_PARAMS_NAME`) |
| QA visual | 20 screenshot (terang/gelap, 1672×941) direview; render tambahan 1520×848, 1366×728, 1150×700 (terang & gelap) untuk tata letak responsif; jendela nyata 125% = 1520×848 di (8,8)–(1528,856) |
| QA sinyal live | Multi-tone 100 Hz/1 kHz/4 kHz/10 kHz via endpoint default → loopback → DSP → analyzer: 4 peak sesuai frekuensi, Peak −4.6 dBFS, RMS −12.6 dBFS, 0 clipped, shared parameter block Normal (`artifacts\qa\live-shots`) |
