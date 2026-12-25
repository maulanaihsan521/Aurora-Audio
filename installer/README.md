# Installer & Uninstaller — AURORA AUDIO PROFESSIONAL v1.0.0

Proyek installer berada di [`src\installer\AuroraAudio.Setup`](../src/installer/AuroraAudio.Setup)
dan dibangun sebagai satu file `.exe` self-contained oleh `scripts\package.ps1`
(hasil: `artifacts\release\AuroraAudio.Setup.exe`).

Folder `installer/` ini hanya berisi penunjuk; tidak ada skrip Inno Setup/NSIS terpisah.
Installer ditulis dalam C# (.NET 8, konsol) agar dapat diuji di sandbox tanpa admin dan
memiliki logika backup/rollback APO yang eksplisit.

## Ringkasan fungsi

- Instalasi per-user ke `%LOCALAPPDATA%\Programs\AuroraAudio` (tanpa admin).
- Shortcut Start Menu (`Aurora Audio\Aurora Audio Professional.lnk`, `Uninstall Aurora Audio.lnk`)
  dan Desktop (`Aurora Audio Professional.lnk`), kecuali `--no-desktop-shortcut`.
- Entri Uninstall HKCU: `Software\Microsoft\Windows\CurrentVersion\Uninstall\AuroraAudioProfessional`.
- Mode: interaktif (menampilkan rencana + konfirmasi), `--silent`, `--dry-run`, `--sandbox`.
- APO **tidak pernah** didaftarkan otomatis; hanya dengan `--with-apo` (+ konfirmasi eksplisit /
  `--confirm-apo` pada mode senyap) dan hak Administrator.
- Uninstaller: `AuroraAudio.Setup.exe --uninstall [--remove-data] [--remove-apo] [--silent]`.

Dokumentasi lengkap: [`docs\BUILD.md`](../docs/BUILD.md) dan [`docs\APO_SETUP.md`](../docs/APO_SETUP.md).
