# APO SETUP — AURORA AUDIO PROFESSIONAL v1.0.0

> ## ⚠️ STATUS SAAT INI: **BELUM TERDAFTAR · BELUM TERVERIFIKASI**
>
> - `AuroraAudioAPO.dll` **sudah dibangun** dan lolos **47 check** kontrak COM/APO tanpa registry
>   (`artifacts\build\native\tests\apo_tests.exe`: 41 check kontrak + 6 check jalur shared-parameter
>   seqlock pada mapping unik tes).
> - APO **tidak** didaftarkan ke registry pada mesin build ini.
> - Aktivasi APO di dalam `audiodg.exe` pada endpoint render nyata **belum pernah diuji**.
> - Diagnostics menampilkan **System-Wide APO: Not Available**. **Shared Parameter Block** dapat
>   tampil `Normal` setelah monitor berjalan (blok `Local\AuroraAudio.SharedParams.v1` dibuka dan
>   parameter dipublikasikan) atau `Not Available` bila status diperiksa sebelum publikasi — itu
>   status jujur, bukan bukti APO aktif.
> - Tanpa APO aktif, aplikasi **hanya** menjalankan monitor loopback + DSP + analyzer; suara yang
>   terdengar dari speaker/headphone **tidak diubah** oleh Aurora Audio.

Dokumen ini menjelaskan apa yang tersedia, risiko, dan prosedur pendaftaran opsional yang
**hanya boleh dijalankan dengan persetujuan Administrator di mesin uji**.

---

## 1. Apa yang Disertakan

| Item | Nilai |
|---|---|
| DLL | `native\win-x64\AuroraAudioAPO.dll` (di payload: `<install>\native\win-x64\`) |
| CLSID | `{7C2E9C4B-6A1F-4E77-9B1E-5B6D1A9F0A01}` |
| Jenis | Endpoint Effect APO (EFX), in-process COM server |
| Antarmuka | `IAudioProcessingObject`, `IAudioProcessingObjectConfiguration`, `IAudioProcessingObjectRT`, `IAudioSystemEffects`, `IAudioSystemEffects2` |
| Format | Float32 (`WAVE_FORMAT_IEEE_FLOAT` atau extensible 32-bit), 1–16 kanal, 8–384 kHz, 1:1 frame |
| Ekspor DLL | `DllGetClassObject`, `DllCanUnloadNow`, `DllRegisterServer`, `DllUnregisterServer`. Installer **tidak** memakai `regsvr32`; `DllRegisterServer` hanya menulis kunci COM CLSID (tanpa `FxProperties`/backup) sehingga tidak disarankan sebagai jalur utama. |
| DSP di APO | `DspProcessor` yang sama dengan monitor; parameter dibaca non-blocking dari shared memory `Local\AuroraAudio.SharedParams.v1` (seqlock). Tanpa shared block/parameter, default-nya netral (pass-through). |
| Latency | `GetLatency()` mengembalikan `0` (tanpa look-ahead) |

## 2. Risiko & Peringatan Penting

1. **Mengubah registry HKLM** (`SOFTWARE\Classes\CLSID\{...}` dan `FxProperties` endpoint render)
   memerlukan hak Administrator dan memengaruhi **seluruh suara sistem** pada endpoint tersebut.
2. **Restart layanan audio (`Audiosrv`/`AudioEndpointBuilder`) atau reboot** diperlukan agar APO dimuat.
3. **APO pihak ketiga harus valid dan pada praktiknya ditandatangani/dipasang melalui INF driver
   yang sesuai.** Windows 10/11 dapat menolak atau mengabaikan DLL yang tidak memenuhi persyaratan
   `audiodg.exe` (mis. proteksi proses / validasi tanda tangan). Prosedur manual di bawah **tidak
   menjamin** APO dimuat dan dapat menyebabkan audio tidak keluar sampai perubahan di-rollback.
4. **Lakukan hanya di mesin uji** dengan System Restore point / backup registry dan akses fisik
   untuk memulihkan audio. Jangan di mesin kerja utama.
5. **Parameter shared memory belum teruji lintas sesi** antara aplikasi pengguna dan `audiodg.exe`.
   Bila APO termuat tetapi parameter tidak terbaca, APO akan berjalan netral (pass-through).
6. **Jangan** menganggap fitur ini selesai sampai diukur pada endpoint nyata. Status UI
   `Registered (not verified)` berarti kunci registry ada, **bukan** bukti suara berubah.

## 3. Pendaftaran Opsional lewat Installer

Installer **tidak pernah** mendaftarkan APO secara otomatis. Satu-satunya jalur adalah:

```powershell
# Jalankan PowerShell sebagai Administrator, di mesin uji
artifacts\release\AuroraAudio.Setup.exe --with-apo
```

- Mode interaktif meminta Anda mengetik **`YA`** setelah menjelaskan risiko dan tujuan.
- Mode senyap: `AuroraAudio.Setup.exe --silent --with-apo --confirm-apo` (tetap butuh hak Administrator).
- Tanpa Administrator, permintaan APO **dilewati** dan installer melaporkannya.
- Mode `--sandbox` selalu melewati APO.

### Yang dilakukan registrar (dan hanya jika dikonfirmasi)

1. Membuat backup JSON di:
   `%ProgramData%\AuroraAudio\apo-backups\apo-register-<yyyyMMdd-HHmmss>.json`
   berisi status kunci COM sebelumnya dan nilai `FxProperties` semua endpoint render aktif.
2. Menulis `HKLM\SOFTWARE\Classes\CLSID\{7C2E9C4B-...}\InprocServer32`:
   - `(Default)` = `<install>\native\win-x64\AuroraAudioAPO.dll`
   - `ThreadingModel` = `Both`
3. Untuk setiap endpoint render **aktif** (`MMDevices\Audio\Render\{endpointId}`), menambahkan CLSID
   ke nilai `REG_MULTI_SZ`:
   `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render\{endpointId}\FxProperties`
   dengan nama nilai `{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},15`
   (tanpa menduplikasi bila sudah ada).
4. Jika terjadi kesalahan di tengah proses, perubahan di-rollback dari backup.
5. Restart layanan audio/reboot **tidak** dilakukan otomatis.

### Unregister lewat installer

```powershell
# PowerShell sebagai Administrator; hanya menghapus jika COM InprocServer32 menunjuk ke folder instalasi ini
artifacts\release\AuroraAudio.Setup.exe --uninstall --remove-apo
# mode senyap: tambahkan --silent
```

- Tanpa `--remove-apo`, uninstaller tidak menghapus pendaftaran APO.
- Tanpa Administrator, penghapusan APO dilewati dan dilaporkan.
- Backup JSON baru dibuat sebelum penghapusan; CLSID dihapus dari `FxProperties` (nilai dikosongkan
  jika tidak ada entri lain), lalu kunci `CLSID` dihapus.
- Restart layanan audio/reboot tetap diperlukan agar perubahan berlaku.

## 4. Rollback Manual (Bila Audio Bermasalah)

1. Buka **PowerShell sebagai Administrator**.
2. Pulihkan dari backup JSON terbaru di `%ProgramData%\AuroraAudio\apo-backups\`, atau hapus manual:
   - Hapus kunci `HKLM\SOFTWARE\Classes\CLSID\{7C2E9C4B-6A1F-4E77-9B1E-5B6D1A9F0A01}`.
   - Pada `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render\{id}\FxProperties`,
     hapus `{7C2E9C4B-6A1F-4E77-9B1E-5B6D1A9F0A01}` dari nilai `{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},15`
     (hapus nilai bila menjadi kosong).
3. Restart layanan audio:
   ```powershell
   Restart-Service Audiosrv -Force
   ```
   atau reboot.
4. Alternatif paling aman: System Restore ke titik sebelum pengujian.

## 5. Checklist Verifikasi di Mesin Uji (BELUM DILAKUKAN)

- [ ] Buat System Restore point dan salin registry `HKLM\SOFTWARE\Classes\CLSID` + cabang `MMDevices\Audio\Render`.
- [ ] Install Aurora Audio di folder uji, jalankan aplikasi, mainkan audio, pastikan monitor loopback Normal.
- [ ] Daftarkan APO dengan `--with-apo` (admin, konfirmasi `YA`), simpan path backup JSON.
- [ ] Restart layanan audio/reboot.
- [ ] Buka **Diagnostics**: pastikan **System-Wide APO** berubah menjadi `Registered (not verified)`.
      (Jika masih `Not Available`, periksa `InprocServer32` dan nilai `FxProperties`.)
- [ ] Ubah EQ secara drastis (mis. semua band +12 dB) lalu ukur output endpoint dengan loopback
      perekam terpisah / alat ukur untuk membuktikan **suara benar-benar berubah**.
- [ ] Periksa log Event Viewer (`Microsoft-Windows-Audio`/`audiodg`) untuk kegagalan pemuatan APO.
- [ ] Uji rollback dan pastikan audio kembali normal.
- [ ] Perbarui dokumen dan UI hanya setelah semua langkah di atas lulus.

## 6. Ringkasan Kejujuran Status

| Aspek | Status |
|---|---|
| Kode APO & build | Selesai |
| Uji kontrak COM tanpa registry | Lulus (47 check: 41 kontrak + 6 seqlock shared-parameter) |
| Registrasi HKLM | Tidak dijalankan di lingkungan build |
| Pemuatan di `audiodg.exe` | Belum diuji |
| Efek audible system-wide | **Belum terverifikasi** |
| Kemampuan rollback | Diimplementasikan di installer (diuji secara kode, belum diuji terhadap kegagalan audio nyata) |
