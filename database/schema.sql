-- AURORA AUDIO PROFESSIONAL v1.0.0 — referensi skema SQLite
-- Sumber kebenaran migrasi: src/desktop/AuroraAudio.Infrastructure/SqlitePresetStore.cs
-- (migrasi versi 1 "core-schema").
--
-- Database default: %LOCALAPPDATA%\AuroraAudio\aurora.db (mode WAL, foreign_keys=ON).
-- Seed 12 preset pabrik, 6 profil headphone, dan pengaturan default dilakukan oleh
-- aplikasi secara idempoten saat InitializeAsync() pertama kali; file ini hanya
-- mendokumentasikan struktur tabel yang dibuat (10 tabel aplikasi).

PRAGMA journal_mode = WAL;
PRAGMA foreign_keys = ON;

-- 1. Versi skema yang telah diterapkan
CREATE TABLE IF NOT EXISTS schema_migrations (
    version INTEGER PRIMARY KEY,
    name TEXT NOT NULL,
    applied_at TEXT NOT NULL
);

-- 2. Pengaturan aplikasi (key/value): theme, language, start_with_windows,
--    minimize_to_tray, start_minimized, audio_mode, fft_size, ui_fps,
--    headphone_profile, headphone_enabled, preset_filter, last_preset_id
CREATE TABLE IF NOT EXISTS app_settings (
    key TEXT PRIMARY KEY,
    value TEXT NOT NULL
);

-- 3. Preset suara (12 pabrik + kustom). params_json = DspState terserialisasi.
CREATE TABLE IF NOT EXISTS presets (
    id TEXT PRIMARY KEY,
    name TEXT NOT NULL,
    category TEXT NOT NULL,
    description TEXT,
    is_factory INTEGER NOT NULL DEFAULT 0,
    is_favorite INTEGER NOT NULL DEFAULT 0,
    is_custom INTEGER NOT NULL DEFAULT 0,
    sort_order INTEGER NOT NULL DEFAULT 0,
    params_json TEXT NOT NULL,
    created_at TEXT NOT NULL,
    updated_at TEXT NOT NULL,
    usage_count INTEGER NOT NULL DEFAULT 0,
    last_used_at TEXT
);

-- 4. Riwayat snapshot EQ (disimpan maksimal 100 entri terbaru)
CREATE TABLE IF NOT EXISTS eq_snapshots (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    label TEXT NOT NULL,
    params_json TEXT NOT NULL,
    created_at TEXT NOT NULL
);

-- 5. Cache perangkat audio yang pernah terlihat
CREATE TABLE IF NOT EXISTS devices (
    id TEXT PRIMARY KEY,
    name TEXT NOT NULL,
    flow TEXT NOT NULL,
    manufacturer TEXT,
    sample_rate INTEGER,
    channels INTEGER,
    bits_per_sample INTEGER,
    is_default INTEGER NOT NULL DEFAULT 0,
    state TEXT,
    last_seen_at TEXT NOT NULL
);

-- 6. Riwayat event perangkat (created / removed / state / default)
CREATE TABLE IF NOT EXISTS device_events (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    timestamp TEXT NOT NULL,
    event_type TEXT NOT NULL,
    device_id TEXT,
    message TEXT NOT NULL
);

-- 7. Log aktivitas aplikasi
CREATE TABLE IF NOT EXISTS logs (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    timestamp TEXT NOT NULL,
    level TEXT NOT NULL,
    source TEXT NOT NULL,
    message TEXT NOT NULL
);

-- 8. Hasil pemeriksaan diagnostik (satu baris per check + ringkasan)
CREATE TABLE IF NOT EXISTS diagnostics (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    generated_at TEXT NOT NULL,
    name TEXT NOT NULL,
    status TEXT NOT NULL,
    detail TEXT,
    overall_status TEXT NOT NULL,
    summary TEXT
);

-- 9. Profil koreksi headphone (6 profil pabrik)
CREATE TABLE IF NOT EXISTS headphone_profiles (
    id TEXT PRIMARY KEY,
    name TEXT NOT NULL,
    description TEXT,
    preamp_db REAL NOT NULL DEFAULT 0,
    filters_json TEXT NOT NULL,
    is_factory INTEGER NOT NULL DEFAULT 1,
    updated_at TEXT NOT NULL
);

-- 10. Catatan sesi audio
CREATE TABLE IF NOT EXISTS audio_sessions (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    started_at TEXT NOT NULL,
    device_name TEXT,
    sample_rate INTEGER,
    channels INTEGER,
    error TEXT
);

CREATE INDEX IF NOT EXISTS idx_logs_timestamp ON logs(timestamp DESC);
CREATE INDEX IF NOT EXISTS idx_device_events_timestamp ON device_events(timestamp DESC);

-- Catatan: SQLite juga membuat tabel internal sqlite_sequence karena AUTOINCREMENT.
-- Total tabel aplikasi = 10 (di atas) + sqlite_sequence (internal).
