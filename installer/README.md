# Installer & Uninstaller — AURORA AUDIO PROFESSIONAL v1.0.0

Proyek installer berada di [`src\installer\AuroraAudio.Setup`](../src/installer/AuroraAudio.Setup)
dan dibangun oleh `scripts\package.ps1` sebagai **satu file EXE self-contained dengan payload
tertanam di dalamnya**:

- `artifacts\AuroraAudio-1.0.0-win-x64-Setup.exe` (97,2 MB) — installer standalone untuk publikasi
- `artifacts\release\AuroraAudio.Setup.exe` — berkas yang sama di folder rilis

Installer dapat dijalankan dari folder mana pun (tidak memerlukan folder `payload` di sampingnya),
mengekstrak payload tertanam ke folder sementara, menyalin aplikasi, lalu menghapus folder sementara
itu. Folder `installer/` ini hanya berisi penunjuk; tidak ada skrip Inno Setup/NSIS terpisah.
Installer ditulis dalam C# (.NET 8, konsol) agar dapat diuji di sandbox tanpa admin dan
memiliki logika backup/rollback APO yang eksplisit.

## Ringkasan fungsi

- Instalasi per-user ke `%LOCALAPPDATA%\Programs\AuroraAudio` (tanpa admin, tanpa perlu .NET terpasang).
- Shortcut Start Menu (`Aurora Audio\Aurora Audio Professional.lnk`, `Uninstall Aurora Audio.lnk`)
  dan Desktop (`Aurora Audio Professional.lnk`), kecuali `--no-desktop-shortcut`.
- Entri Uninstall HKCU: `Software\Microsoft\Windows\CurrentVersion\Uninstall\AuroraAudioProfessional`.
- Mode: interaktif (klik dua kali → rencana + konfirmasi sekali, jendela ditahan dengan "Tekan Enter
  untuk menutup"), `--silent` (otomatis penuh), `--dry-run`, `--sandbox`.
- APO **tidak pernah** didaftarkan otomatis; hanya dengan `--with-apo` (+ konfirmasi eksplisit /
  `--confirm-apo` pada mode senyap) dan hak Administrator.
- Uninstaller: `AuroraAudio.Setup.exe --uninstall [--remove-data] [--remove-apo] [--silent]`
  (juga tersedia di `%LOCALAPPDATA%\Programs\AuroraAudio\AuroraAudio.Setup.exe` dan Start Menu).

Dokumentasi lengkap: [`docs\BUILD.md`](../docs/BUILD.md) dan [`docs\APO_SETUP.md`](../docs/APO_SETUP.md).
