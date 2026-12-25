# TROUBLESHOOTING — AURORA AUDIO PROFESSIONAL v1.0.0

Panduan masalah umum berdasarkan implementasi nyata. Status yang tampil di UI selalu berasal
dari hasil pemeriksaan; banyak "masalah" sebenarnya adalah **status jujur** platform.

---

## 1. Aplikasi & Build

### `AuroraAudio.exe` gagal: ".NET runtime not found" / tidak mau jalan
- `AuroraAudio.exe` di output build (`bin\Debug\...`) adalah *apphost* yang memerlukan .NET 8 di `PATH`.
- Jalankan lewat host lokal:
  ```powershell
  .\.tools\dotnet\dotnet.exe src\desktop\AuroraAudio.App\bin\Debug\net8.0-windows\AuroraAudio.dll
  ```
- Atau gunakan installer standalone **`AuroraAudio-1.0.0-win-x64-Setup.exe`** (atau `artifacts\release\payload\AuroraAudio.exe`) yang self-contained dan tidak memerlukan .NET terpasang.

### `DllNotFoundException: AuroraAudioNative.dll` / engine tidak tersedia
- Bangun native lebih dulu: `scripts\build_native.cmd`.
- Pastikan `AuroraAudioNative.dll` (dan `AuroraAudioAPO.dll`) ada di:
  `<output app>\native\win-x64\`.
- Untuk `device_tests.exe` / `apo_tests.exe`: jalankan dengan **working directory** `artifacts\native\win-x64`
  (kalau tidak, muncul `GetLastError=126`).
- Cara termudah menjalankan ketiga suite native: `powershell -NoProfile -ExecutionPolicy Bypass -File scripts\test_native.ps1`
  (di mesin/CI tanpa endpoint render default, cek live `device_tests` dilaporkan `[skip]` secara jujur).
- `dotnet test` menyalin DLL native dari `artifacts\native\win-x64` saat build.

### Build gagal / NuGet tidak ditemukan
- Pastikan koneksi ke `api.nuget.org` atau cache lokal tersedia.
- `AuroraAudio.sln` memakai `Directory.Build.props` (LangVersion 12, Nullable enable, Version 1.0.0).
- Untuk build bersih, lihat `docs\BUILD.md` bagian 9.

### Jendela terpotong / layar 125% / teks terpotong pada jendela sempit
- Jendela menyesuaikan work area otomatis (`FitToWorkArea`); pada layar 1920×1080 @125% jendela
  menjadi 1520×848 di posisi (8,8) tanpa memotong title bar atau sidebar.
- Area halaman dapat digulir bila tinggi jendela lebih kecil dari konten (mis. 1366×728 atau 1150×700).
- Pada lebar sempit, teks footer/hero/header grafik dipendekkan dengan elipsis; "Belum tersedia."
  tetap utuh. Untuk menguji ulang: `AuroraAudio.dll --screenshot <dir> --pages all --theme light --width 1150 --height 700 --db <db>`.

## 2. Monitor Loopback

### Dashboard: "Monitor Siaga" / gagal start
Periksa berurutan:
1. Apakah ada **default output device** aktif? (Settings → System → Sound, atau halaman Devices.)
2. Apakah layanan audio Windows (`Audiosrv`, `AudioEndpointBuilder`) berjalan?
3. Apakah aplikasi lain memegang perangkat dalam mode *exclusive*?
4. Lihat **Diagnostics → Log Aktivitas Terakhir** (80 entri terbaru) atau tabel `logs` pada database.
5. Coba **Mulai Monitor** di Dashboard atau tombol **Segarkan Perangkat**.

### Tampilan tidak memproses audio yang saya dengar
- Normal: yang diproses adalah **loopback capture** dari endpoint render default untuk monitoring.
  Aplikasi tidak mengubah suara yang keluar dari speaker/headphone.
- Pemrosesan audible memerlukan APO system-wide (opsional, belum terverifikasi). Lihat `docs\APO_SETUP.md`.

### Spectrum Analyzer kosong / "Senyap / tidak ada sinyal"
- Tidak ada audio yang sedang diputar di endpoint render default, atau sinyal hening.
- Putar suara di aplikasi apa pun ke **default output** lalu buka Dashboard. Loopback shared-mode
  akan menangkap mix tersebut dan analyzer 64 band akan bergerak sesuai sinyal nyata.
- Jika audio diputar ke perangkat non-default, loopback default tidak menangkapnya.
- Mode screenshot berjalan beberapa detik tanpa audio; wajar bila analisis hening.

### Latency selalu "Belum tersedia." dan Diagnostics = Warning
- Bukan bug. WASAPI **shared mode** melaporkan `GetStreamLatency() = 0 ms`; aplikasi menolak
  mengarang angka. Nilai `0` diperlakukan sebagai tidak tersedia.
- **Device period** (`10,67 ms` pada mesin audit) tetap ditampilkan terpisah sebagai informasi nyata.
- Karena satu pemeriksaan (Stream Latency) berstatus peringatan/informasi tidak tersedia, status
  keseluruhan Diagnostics = `Warning`. Ini disengaja dan jujur.

### CPU Usage naik saat screenshot atau terasa berat
- `CPU Usage` = waktu CPU proses (`Process.TotalProcessorTime`) dinormalisasi jumlah logical core.
  Peak sesaat wajar. Saat screenshot off-screen, render WPF menaikkan angka sementara.
- Sejak iterasi review 24 Des 2026, kartu live Dashboard tidak lagi memakai `DropShadowEffect`
  (bayangan 3 lapis border murah), label dibatasi ±5 Hz, dan halaman non-aktif tidak memproses
  snapshot. Pada mesin uji 4 core, Dashboard ±25–33% one-core (sebelumnya ±58%).
- Pilih **UI FPS 15** di Settings, atau mode audio **Responsif / Seimbang** (FFT 1024/2048) untuk
  mengurangi beban analyzer.

## 3. Perangkat

### Endpoint tidak muncul atau datanya basi
- Klik **Segarkan Perangkat** di halaman Devices (memanggil enumerasi Core Audio ulang).
- Endpoint berstatus `NotPresent`/nonaktif tetap ditampilkan dengan format **"Belum tersedia."**
  bila Windows tidak memberi format aktif.
- Jumlah endpoint dapat berubah saat perangkat dicolok/dicabut; notifikasi `IMMNotificationClient`
  dan polling berkala memperbarui daftar.

### Badge "Default" membingungkan
- Badge kini spesifik per role: `Default Console`, `Default Comms`, `Default Multimedia`,
  kombinasi (mis. `Default Console/Comms`), atau `Default (All)` bila perangkat memegang ketiga role.
- `Default` tanpa keterangan hanya muncul bila flag default berasal dari sumber yang tidak merinci role.

## 4. APO & Shared Parameter Block

### Diagnostics: "System-Wide APO: Not Available"
- Normal pada instalasi default: COM CLSID dan endpoint `FxProperties` belum terdaftar.
- Lihat `docs\APO_SETUP.md` untuk prosedur opsional (butuh admin, mesin uji, dan belum terverifikasi).

### "Shared Parameter Block: Not Available" / "Belum dibuka"
- Biasanya `Normal`: saat sesi memuat preset awal, `AudioEngineService.ApplyParams` membuka blok
  `Local\AuroraAudio.SharedParams.v1` dan mempublikasikan parameter (seqlock), jadi monitor yang
  berjalan sudah menandainya `Normal` walau APO belum terpasang. Ini hanya berarti blok tersedia
  untuk dibaca APO, **bukan** bukti APO aktif.
- Jika tertulis `Not Available`: halaman diperiksa sebelum `ApplyParams` pertama atau native bridge
  gagal membuka blok. Coba buka ulang Diagnostics setelah monitor berjalan, ubah slider EQ/preamp,
  lalu periksa log (`Shared parameter block open failed` / `publish failed`).

### Setelah mendaftarkan APO, suara hilang atau aneh
- Segera rollback: `AuroraAudio.Setup.exe --uninstall --remove-apo` (Administrator), atau ikuti
  langkah rollback manual di `docs\APO_SETUP.md`, lalu restart layanan audio / reboot.
- Pemulihan paling aman: System Restore.

## 5. Preset & Database

### Import preset gagal / "tidak ada preset valid"
- Format yang diterima: satu objek preset, array `[...]`, atau `{ "presets": [...] }`.
- Properti `name` dan `params` wajib ada untuk impor format objek tunggal.
- Nilai di luar batas di-*clamp* otomatis; koreksi headphone dari file impor sengaja dihapus.
- JSON rusak/asing ditolak dengan pesan kesalahan.

### Database tidak bisa ditulis / "access denied" / database locked
- Lokasi default: `%LOCALAPPDATA%\AuroraAudio\aurora.db` (boleh ditulis tanpa admin).
- Gunakan `--db <path>` untuk memindahkan database ke folder yang diizinkan.
- Tutup instance aplikasi lain yang memakai database yang sama.
- **Controlled Folder Access** dapat memblokir penulisan di bawah `Music`, `Documents`, `Desktop`, dll.
  Di lingkungan build ini, folder `C:\Users\lenovo\Music\APLIKASI AURORA AUDIO` diblokir sehingga
  proyek direlokasi ke `C:\Users\lenovo\Projects\AuroraAudio`.

### Reset data aplikasi
- Tutup aplikasi, lalu hapus `%LOCALAPPDATA%\AuroraAudio\aurora.db` (dan `-wal`/`-shm` bila ada).
  Aplikasi akan membuat ulang 10 tabel + seed 12 preset saat dijalankan kembali.
- Atau jalankan uninstaller dengan `--remove-data` (menghapus database & pengaturan).

## 6. Installer & Uninstaller

| Gejala | Penyebab & solusi |
|---|---|
| `[GAGAL] Payload tidak lengkap ...` | Pada installer standalone resmi, payload tertanam diekstrak otomatis — pesan ini berarti EXE rusak/tidak lengkap; unduh ulang dari GitHub Releases. Jika memakai installer tanpa payload tertanam, sertakan folder `payload` di samping EXE atau tunjuk `--source <folder>`. |
| `Folder payload dan folder instalasi sama` | Jalankan installer dari folder paket, bukan dari dalam folder tujuan. |
| Windows SmartScreen memblokir installer | Paket belum ditandatangani digital; pilih *More info → Run anyway* hanya jika diunduh dari repositori resmi, lalu cocokkan SHA-256 dengan `SHA256SUMS.txt`. |
| Jendela installer langsung tertutup saat diklik dua kali | Versi ini menahan jendela dengan "Tekan Enter untuk menutup" setelah selesai/gagal. Jika dijalankan dari skrip, gunakan `--silent` dan periksa `$LASTEXITCODE`. |
| `Aurora Audio sedang berjalan` | Tutup aplikasi sebelum memperbarui/menghapus. |
| `--sandbox membutuhkan --dir` | Mode sandbox wajib menyertakan `--dir <folder>`. |
| `--confirm-apo hanya berlaku bersama --with-apo` | Perbaiki kombinasi opsi; lihat `--help`. |
| Gagal menyalin ke `Program Files` | Instalasi default per-user tidak butuh admin; folder `Program Files` butuh hak Administrator. |
| Folder instalasi tersisa setelah uninstall | File yang masih terkunci (mis. `AuroraAudio.exe` dijalankan dari folder itu) dihapus otomatis ± 2 detik kemudian oleh `cmd rmdir /s /q`. Tunggu beberapa detik lalu periksa kembali. |
| Ingin update | Jalankan installer baru; file aplikasi ditimpa, database & pengaturan pengguna dipertahankan. |

## 7. Log & Lokasi Penting

| Lokasi | Isi |
|---|---|
| `%LOCALAPPDATA%\AuroraAudio\aurora.db` | Database SQLite (10 tabel, termasuk `logs` dan `diagnostics`) |
| `%LOCALAPPDATA%\Programs\AuroraAudio` | Instalasi per-user hasil installer |
| `%ProgramData%\AuroraAudio\apo-backups\` | Backup JSON sebelum registrasi/unregistrasi APO (hanya bila dijalankan admin) |
| `artifacts\screenshots\` | 20 PNG QA |
| `artifacts\qa\err.txt` | Stderr mode screenshot (kosong = tidak ada exception) |
| Halaman **Diagnostics** | 80 log terbaru, status 10 pemeriksaan, ekspor laporan, info sistem |

## 8. Lingkungan Build (Catatan Khusus)

- Folder asli `C:\Users\lenovo\Music\APLIKASI AURORA AUDIO` **tidak dapat ditulis** oleh proses
  build karena Windows Defender Controlled Folder Access. Jangan mengubah konfigurasi keamanan
  Windows tanpa persetujuan admin; gunakan salinan aktif di `C:\Users\lenovo\Projects\AuroraAudio`.
- SDK .NET ada di `.tools\dotnet\dotnet.exe` (bukan `PATH` global). Gunakan path lengkap tersebut
  di setiap perintah build/test.
