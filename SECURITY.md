# Security Policy

## Versi yang Didukung

| Versi | Didukung |
| --- | --- |
| 1.0.x | :white_check_mark: |
| < 1.0 | :x: |

## Melaporkan Kerentanan

- **Jangan** membuka Issue publik untuk masalah keamanan yang belum diperbaiki.
- Gunakan **GitHub Security Advisories**: buka tab **Security** repositori ini → **Report a vulnerability**
  (laporan bersifat privat dan hanya terlihat oleh maintainer).
- Sertakan langkah reproduksi, versi Aurora Audio (terlihat di halaman About / `CHANGELOG`),
  dan dampak yang Anda perkirakan.
- Laporan akan ditinjau dan dijawab secepatnya; perbaikan dirilis sebagai versi baru beserta
  catatan di `docs/CHANGELOG.md`.

## Catatan Keamanan Aplikasi

- Aurora Audio berjalan **per-user tanpa hak Administrator**; pendaftaran APO system-wide hanya
  dilakukan bila diminta eksplisit (`--with-apo --confirm-apo`) dan membutuhkan hak Administrator.
- Aplikasi tidak memuat kunci API, token, atau sertifikat penandatanganan. Database pengguna
  disimpan lokal di `%LOCALAPPDATA%\AuroraAudio`.
- Paket rilis **belum ditandatangani digital**; verifikasi SHA-256 terhadap `SHA256SUMS.txt`
  sebelum memasang.
