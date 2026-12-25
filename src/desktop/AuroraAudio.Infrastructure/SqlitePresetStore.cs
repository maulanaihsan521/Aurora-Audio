using System.Text.Json;
using System.Text.Json.Serialization;
using AuroraAudio.Core.Contracts;
using AuroraAudio.Core.Models;
using Microsoft.Data.Sqlite;

namespace AuroraAudio.Infrastructure;

/// <summary>
/// SQLite persistence (Microsoft.Data.Sqlite, no ORM). The database file is
/// created in %LOCALAPPDATA%\AuroraAudio\aurora.db, unless a path is passed
/// explicitly (used by tests and the portable/screenshot mode).
/// </summary>
public sealed class SqlitePresetStore : IPresetStore, IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly string _dbPath;
    private readonly string _connectionString;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public IReadOnlyList<string> MigrationLog { get; private set; } = Array.Empty<string>();

    public SqlitePresetStore(string? dbPath = null)
    {
        _dbPath = dbPath ?? DefaultDbPath();
        var dir = Path.GetDirectoryName(_dbPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = _dbPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared,
            ForeignKeys = true
        }.ToString();
    }

    public string DatabasePath => _dbPath;

    public static string DefaultDbPath()
    {
        var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(root)) root = AppContext.BaseDirectory;
        return Path.Combine(root, "AuroraAudio", "aurora.db");
    }

    private async Task<SqliteConnection> OpenAsync()
    {
        var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync().ConfigureAwait(false);
        return conn;
    }

    private async Task<T> WithConnectionAsync<T>(Func<SqliteConnection, Task<T>> action)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            await using var conn = await OpenAsync().ConfigureAwait(false);
            return await action(conn).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task WithConnectionAsync(Func<SqliteConnection, Task> action)
    {
        await WithConnectionAsync<object?>(async conn =>
        {
            await action(conn).ConfigureAwait(false);
            return null;
        }).ConfigureAwait(false);
    }

    // ------------------------------------------------------------------
    // Schema (exactly 10 application tables; seeded on first run)
    // ------------------------------------------------------------------
    public async Task InitializeAsync()
    {
        await WithConnectionAsync(async conn =>
        {
            var log = new List<string>();
            await ExecAsync(conn, "PRAGMA journal_mode=WAL;").ConfigureAwait(false);

            var migrations = new (int Version, string Name, string Sql)[]
            {
                (1, "core-schema", """
                    CREATE TABLE IF NOT EXISTS schema_migrations (
                        version INTEGER PRIMARY KEY,
                        name TEXT NOT NULL,
                        applied_at TEXT NOT NULL
                    );
                    CREATE TABLE IF NOT EXISTS app_settings (
                        key TEXT PRIMARY KEY,
                        value TEXT NOT NULL
                    );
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
                    CREATE TABLE IF NOT EXISTS eq_snapshots (
                        id INTEGER PRIMARY KEY AUTOINCREMENT,
                        label TEXT NOT NULL,
                        params_json TEXT NOT NULL,
                        created_at TEXT NOT NULL
                    );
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
                    CREATE TABLE IF NOT EXISTS device_events (
                        id INTEGER PRIMARY KEY AUTOINCREMENT,
                        timestamp TEXT NOT NULL,
                        event_type TEXT NOT NULL,
                        device_id TEXT,
                        message TEXT NOT NULL
                    );
                    CREATE TABLE IF NOT EXISTS logs (
                        id INTEGER PRIMARY KEY AUTOINCREMENT,
                        timestamp TEXT NOT NULL,
                        level TEXT NOT NULL,
                        source TEXT NOT NULL,
                        message TEXT NOT NULL
                    );
                    CREATE TABLE IF NOT EXISTS diagnostics (
                        id INTEGER PRIMARY KEY AUTOINCREMENT,
                        generated_at TEXT NOT NULL,
                        name TEXT NOT NULL,
                        status TEXT NOT NULL,
                        detail TEXT,
                        overall_status TEXT NOT NULL,
                        summary TEXT
                    );
                    CREATE TABLE IF NOT EXISTS headphone_profiles (
                        id TEXT PRIMARY KEY,
                        name TEXT NOT NULL,
                        description TEXT,
                        preamp_db REAL NOT NULL DEFAULT 0,
                        filters_json TEXT NOT NULL,
                        is_factory INTEGER NOT NULL DEFAULT 1,
                        updated_at TEXT NOT NULL
                    );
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
                    """)
            };

            foreach (var m in migrations)
            {
                var exists = await ScalarLongAsync(conn,
                    "SELECT COUNT(1) FROM sqlite_master WHERE type='table' AND name='schema_migrations';").ConfigureAwait(false);
                if (exists > 0)
                {
                    var applied = await ScalarLongAsync(conn,
                        $"SELECT COUNT(1) FROM schema_migrations WHERE version={m.Version};").ConfigureAwait(false);
                    if (applied > 0) continue;
                }
                await ExecAsync(conn, m.Sql).ConfigureAwait(false);
                await ExecAsync(conn,
                    $"INSERT OR IGNORE INTO schema_migrations(version,name,applied_at) VALUES({m.Version},'{m.Name}','{Iso(DateTime.UtcNow)}');")
                    .ConfigureAwait(false);
                log.Add($"applied migration {m.Version}:{m.Name}");
            }
            MigrationLog = log;
            await SeedPresetsAsync(conn).ConfigureAwait(false);
            await SeedHeadphoneProfilesAsync(conn).ConfigureAwait(false);
            await SeedSettingsAsync(conn).ConfigureAwait(false);
        }).ConfigureAwait(false);
    }

    private static async Task SeedPresetsAsync(SqliteConnection conn)
    {
        foreach (var preset in BuiltInPresets.CreateAll())
        {
            var exists = await ScalarLongAsync(conn,
                $"SELECT COUNT(1) FROM presets WHERE id='{Esc(preset.Id)}';").ConfigureAwait(false);
            if (exists > 0) continue;
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO presets(id,name,category,description,is_factory,is_favorite,is_custom,sort_order,params_json,created_at,updated_at,usage_count)
                VALUES($id,$name,$category,$desc,$factory,0,0,$order,$json,$created,$updated,0);
                """;
            cmd.Parameters.AddWithValue("$id", preset.Id);
            cmd.Parameters.AddWithValue("$name", preset.Name);
            cmd.Parameters.AddWithValue("$category", preset.Category);
            cmd.Parameters.AddWithValue("$desc", preset.Description);
            cmd.Parameters.AddWithValue("$factory", preset.IsFactory ? 1 : 0);
            cmd.Parameters.AddWithValue("$order", preset.SortOrder);
            cmd.Parameters.AddWithValue("$json", JsonSerializer.Serialize(preset.Params, JsonOptions));
            cmd.Parameters.AddWithValue("$created", Iso(preset.CreatedAt));
            cmd.Parameters.AddWithValue("$updated", Iso(preset.UpdatedAt));
            await cmd.ExecuteNonQueryAsync().ConfigureAwait(false);
        }
    }

    private static async Task SeedHeadphoneProfilesAsync(SqliteConnection conn)
    {
        foreach (var hp in HeadphoneProfiles.All)
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO headphone_profiles(id,name,description,preamp_db,filters_json,is_factory,updated_at)
                VALUES($id,$name,$desc,$preamp,$filters,1,$updated)
                ON CONFLICT(id) DO UPDATE SET name=excluded.name, description=excluded.description,
                    preamp_db=excluded.preamp_db, filters_json=excluded.filters_json, updated_at=excluded.updated_at;
                """;
            cmd.Parameters.AddWithValue("$id", hp.Id);
            cmd.Parameters.AddWithValue("$name", hp.Name);
            cmd.Parameters.AddWithValue("$desc", hp.Description);
            cmd.Parameters.AddWithValue("$preamp", hp.PreampDb);
            cmd.Parameters.AddWithValue("$filters", JsonSerializer.Serialize(hp.Filters, JsonOptions));
            cmd.Parameters.AddWithValue("$updated", Iso(DateTime.UtcNow));
            await cmd.ExecuteNonQueryAsync().ConfigureAwait(false);
        }
    }

    private static async Task SeedSettingsAsync(SqliteConnection conn)
    {
        var defaults = new Dictionary<string, string>
        {
            ["theme"] = "light",
            ["language"] = "id",
            ["start_with_windows"] = "false",
            ["minimize_to_tray"] = "false",
            ["start_minimized"] = "false",
            ["audio_mode"] = "Hi-Res Quality",
            ["fft_size"] = "4096",
            ["ui_fps"] = "30",
            ["headphone_profile"] = "balanced",
            ["headphone_enabled"] = "true",
            ["preset_filter"] = "all",
            ["last_preset_id"] = "factory-vocal-clarity"
        };
        foreach (var kv in defaults)
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "INSERT OR IGNORE INTO app_settings(key,value) VALUES($k,$v);";
            cmd.Parameters.AddWithValue("$k", kv.Key);
            cmd.Parameters.AddWithValue("$v", kv.Value);
            await cmd.ExecuteNonQueryAsync().ConfigureAwait(false);
        }
    }

    // ------------------------------------------------------------------
    // Presets
    // ------------------------------------------------------------------
    public Task<List<Preset>> GetAllAsync() => WithConnectionAsync(async conn =>
    {
        var list = new List<Preset>();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id,name,category,description,is_factory,is_favorite,is_custom,sort_order,params_json,created_at,updated_at
            FROM presets ORDER BY is_factory DESC, sort_order ASC, name COLLATE NOCASE ASC;
            """;
        await using var r = await cmd.ExecuteReaderAsync().ConfigureAwait(false);
        while (await r.ReadAsync().ConfigureAwait(false))
        {
            list.Add(ReadPreset(r));
        }
        return list;
    });

    public Task<Preset?> GetAsync(string id) => WithConnectionAsync(async conn =>
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id,name,category,description,is_factory,is_favorite,is_custom,sort_order,params_json,created_at,updated_at
            FROM presets WHERE id=$id;
            """;
        cmd.Parameters.AddWithValue("$id", id);
        await using var r = await cmd.ExecuteReaderAsync().ConfigureAwait(false);
        return await r.ReadAsync().ConfigureAwait(false) ? ReadPreset(r) : null;
    });

    private static Preset ReadPreset(SqliteDataReader r)
    {
        var preset = new Preset
        {
            Id = r.GetString(0),
            Name = r.GetString(1),
            Category = r.GetString(2),
            Description = r.IsDBNull(3) ? string.Empty : r.GetString(3),
            IsFactory = r.GetInt64(4) != 0,
            IsFavorite = r.GetInt64(5) != 0,
            IsCustom = r.GetInt64(6) != 0,
            SortOrder = (int)r.GetInt64(7),
            Params = DeserializeState(r.GetString(8)),
            CreatedAt = ParseIso(r.GetString(9)),
            UpdatedAt = ParseIso(r.GetString(10))
        };
        return preset;
    }

    private static DspState DeserializeState(string json)
    {
        try
        {
            var state = JsonSerializer.Deserialize<DspState>(json, JsonOptions) ?? DspState.CreateDefault();
            state.GraphicGains = state.GraphicGains is { Length: DspConstants.MaxGraphicBands }
                ? state.GraphicGains
                : Resize(state.GraphicGains);
            state.ParametricFilters ??= new();
            state.HeadphoneFilters ??= new();
            return state;
        }
        catch
        {
            return DspState.CreateDefault();
        }
    }

    private static double[] Resize(double[]? src)
    {
        var dst = new double[DspConstants.MaxGraphicBands];
        if (src != null) Array.Copy(src, dst, Math.Min(src.Length, dst.Length));
        return dst;
    }

    public Task UpsertAsync(Preset preset) => WithConnectionAsync(async conn =>
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO presets(id,name,category,description,is_factory,is_favorite,is_custom,sort_order,params_json,created_at,updated_at)
            VALUES($id,$name,$category,$desc,$factory,$fav,$custom,$order,$json,$created,$updated)
            ON CONFLICT(id) DO UPDATE SET
                name=excluded.name, category=excluded.category, description=excluded.description,
                is_favorite=excluded.is_favorite, is_custom=excluded.is_custom, sort_order=excluded.sort_order,
                params_json=excluded.params_json, updated_at=excluded.updated_at;
            """;
        cmd.Parameters.AddWithValue("$id", preset.Id);
        cmd.Parameters.AddWithValue("$name", preset.Name);
        cmd.Parameters.AddWithValue("$category", preset.Category);
        cmd.Parameters.AddWithValue("$desc", preset.Description ?? string.Empty);
        cmd.Parameters.AddWithValue("$factory", preset.IsFactory ? 1 : 0);
        cmd.Parameters.AddWithValue("$fav", preset.IsFavorite ? 1 : 0);
        cmd.Parameters.AddWithValue("$custom", preset.IsCustom ? 1 : 0);
        cmd.Parameters.AddWithValue("$order", preset.SortOrder);
        cmd.Parameters.AddWithValue("$json", JsonSerializer.Serialize(preset.Params, JsonOptions));
        cmd.Parameters.AddWithValue("$created", Iso(preset.CreatedAt));
        cmd.Parameters.AddWithValue("$updated", Iso(preset.UpdatedAt));
        await cmd.ExecuteNonQueryAsync().ConfigureAwait(false);
    });

    public Task DeleteAsync(string id) => WithConnectionAsync(async conn =>
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM presets WHERE id=$id AND is_factory=0;";
        cmd.Parameters.AddWithValue("$id", id);
        await cmd.ExecuteNonQueryAsync().ConfigureAwait(false);
    });

    // ------------------------------------------------------------------
    // Settings
    // ------------------------------------------------------------------
    public Task<AppSettings> GetSettingsAsync() => WithConnectionAsync(async conn =>
    {
        var values = new Dictionary<string, string>();
        await using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT key,value FROM app_settings;";
            await using var r = await cmd.ExecuteReaderAsync().ConfigureAwait(false);
            while (await r.ReadAsync().ConfigureAwait(false)) values[r.GetString(0)] = r.GetString(1);
        }
        var s = new AppSettings();
        string Get(string key) => values.TryGetValue(key, out var v) ? v : string.Empty;
        if (Get("theme") is { Length: > 0 } theme) s.Theme = theme;
        if (Get("language") is { Length: > 0 } lang) s.Language = lang;
        s.StartWithWindows = Get("start_with_windows") == "true";
        s.MinimizeToTray = Get("minimize_to_tray") == "true";
        s.StartMinimized = Get("start_minimized") == "true";
        if (Get("audio_mode") is { Length: > 0 } mode) s.AudioMode = mode;
        if (int.TryParse(Get("fft_size"), out var fft) && fft > 0) s.FftSize = fft;
        if (int.TryParse(Get("ui_fps"), out var fps) && fps > 0) s.UiFps = fps;
        if (Get("headphone_profile") is { Length: > 0 } hp) s.HeadphoneProfileId = hp;
        s.HeadphoneEnabled = Get("headphone_enabled") != "false";
        if (Get("preset_filter") is { Length: > 0 } pf) s.PresetFilter = pf;
        if (Get("last_preset_id") is { Length: > 0 } lp) s.LastPresetId = lp;
        return s;
    });

    public Task SaveSettingsAsync(AppSettings s) => WithConnectionAsync(async conn =>
    {
        var map = new Dictionary<string, string>
        {
            ["theme"] = s.Theme,
            ["language"] = s.Language,
            ["start_with_windows"] = s.StartWithWindows ? "true" : "false",
            ["minimize_to_tray"] = s.MinimizeToTray ? "true" : "false",
            ["start_minimized"] = s.StartMinimized ? "true" : "false",
            ["audio_mode"] = s.AudioMode,
            ["fft_size"] = s.FftSize.ToString(),
            ["ui_fps"] = s.UiFps.ToString(),
            ["headphone_profile"] = s.HeadphoneProfileId,
            ["headphone_enabled"] = s.HeadphoneEnabled ? "true" : "false",
            ["preset_filter"] = s.PresetFilter,
            ["last_preset_id"] = s.LastPresetId
        };
        await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync().ConfigureAwait(false);
        foreach (var kv in map)
        {
            await using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "INSERT INTO app_settings(key,value) VALUES($k,$v) ON CONFLICT(key) DO UPDATE SET value=excluded.value;";
            cmd.Parameters.AddWithValue("$k", kv.Key);
            cmd.Parameters.AddWithValue("$v", kv.Value ?? string.Empty);
            await cmd.ExecuteNonQueryAsync().ConfigureAwait(false);
        }
        await tx.CommitAsync().ConfigureAwait(false);
    });

    // ------------------------------------------------------------------
    // Logs, device events, diagnostics, snapshots, sessions
    // ------------------------------------------------------------------
    public Task AddLogAsync(LogEntry entry) => WithConnectionAsync(async conn =>
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "INSERT INTO logs(timestamp,level,source,message) VALUES($t,$l,$s,$m);";
        cmd.Parameters.AddWithValue("$t", Iso(entry.Timestamp));
        cmd.Parameters.AddWithValue("$l", entry.Level);
        cmd.Parameters.AddWithValue("$s", entry.Source);
        cmd.Parameters.AddWithValue("$m", entry.Message);
        await cmd.ExecuteNonQueryAsync().ConfigureAwait(false);
        // Keep the log table bounded (last 2000 rows).
        await using var trim = conn.CreateCommand();
        trim.CommandText = "DELETE FROM logs WHERE id NOT IN (SELECT id FROM logs ORDER BY id DESC LIMIT 2000);";
        await trim.ExecuteNonQueryAsync().ConfigureAwait(false);
    });

    public Task<List<LogEntry>> GetRecentLogsAsync(int limit = 80) => WithConnectionAsync(async conn =>
    {
        var list = new List<LogEntry>();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id,timestamp,level,source,message FROM logs ORDER BY id DESC LIMIT $limit;";
        cmd.Parameters.AddWithValue("$limit", Math.Clamp(limit, 1, 1000));
        await using var r = await cmd.ExecuteReaderAsync().ConfigureAwait(false);
        while (await r.ReadAsync().ConfigureAwait(false))
        {
            list.Add(new LogEntry
            {
                Id = r.GetInt64(0),
                Timestamp = ParseIso(r.GetString(1)),
                Level = r.GetString(2),
                Source = r.GetString(3),
                Message = r.GetString(4)
            });
        }
        return list;
    });

    public Task AddDeviceEventAsync(DeviceEventRecord rec) => WithConnectionAsync(async conn =>
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "INSERT INTO device_events(timestamp,event_type,device_id,message) VALUES($t,$e,$d,$m);";
        cmd.Parameters.AddWithValue("$t", Iso(rec.Timestamp));
        cmd.Parameters.AddWithValue("$e", rec.EventType);
        cmd.Parameters.AddWithValue("$d", rec.DeviceId ?? string.Empty);
        cmd.Parameters.AddWithValue("$m", rec.Message);
        await cmd.ExecuteNonQueryAsync().ConfigureAwait(false);
    });

    public Task<List<DeviceEventRecord>> GetRecentDeviceEventsAsync(int limit = 40) => WithConnectionAsync(async conn =>
    {
        var list = new List<DeviceEventRecord>();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id,timestamp,event_type,device_id,message FROM device_events ORDER BY id DESC LIMIT $limit;";
        cmd.Parameters.AddWithValue("$limit", Math.Clamp(limit, 1, 500));
        await using var r = await cmd.ExecuteReaderAsync().ConfigureAwait(false);
        while (await r.ReadAsync().ConfigureAwait(false))
        {
            list.Add(new DeviceEventRecord
            {
                Id = r.GetInt64(0),
                Timestamp = ParseIso(r.GetString(1)),
                EventType = r.GetString(2),
                DeviceId = r.GetString(3),
                Message = r.GetString(4)
            });
        }
        return list;
    });

    public Task SaveDiagnosticsAsync(IEnumerable<DiagnosticCheck> checks, string overall, string summary) => WithConnectionAsync(async conn =>
    {
        await ExecAsync(conn, "DELETE FROM diagnostics;").ConfigureAwait(false);
        var now = Iso(DateTime.UtcNow);
        foreach (var c in checks)
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "INSERT INTO diagnostics(generated_at,name,status,detail,overall_status,summary) VALUES($g,$n,$s,$d,$o,$m);";
            cmd.Parameters.AddWithValue("$g", now);
            cmd.Parameters.AddWithValue("$n", c.Name);
            cmd.Parameters.AddWithValue("$s", c.Status);
            cmd.Parameters.AddWithValue("$d", c.Detail ?? string.Empty);
            cmd.Parameters.AddWithValue("$o", overall);
            cmd.Parameters.AddWithValue("$m", summary);
            await cmd.ExecuteNonQueryAsync().ConfigureAwait(false);
        }
    });

    public Task<List<DiagnosticCheck>> GetLastDiagnosticsAsync() => WithConnectionAsync(async conn =>
    {
        var list = new List<DiagnosticCheck>();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT name,status,detail FROM diagnostics ORDER BY id ASC;";
        await using var r = await cmd.ExecuteReaderAsync().ConfigureAwait(false);
        while (await r.ReadAsync().ConfigureAwait(false))
        {
            list.Add(new DiagnosticCheck { Name = r.GetString(0), Status = r.GetString(1), Detail = r.GetString(2) });
        }
        return list;
    });

    public Task SaveSnapshotAsync(DspState state, string label) => WithConnectionAsync(async conn =>
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "INSERT INTO eq_snapshots(label,params_json,created_at) VALUES($l,$j,$t);";
        cmd.Parameters.AddWithValue("$l", label);
        cmd.Parameters.AddWithValue("$j", JsonSerializer.Serialize(state, JsonOptions));
        cmd.Parameters.AddWithValue("$t", Iso(DateTime.UtcNow));
        await cmd.ExecuteNonQueryAsync().ConfigureAwait(false);
        await using var trim = conn.CreateCommand();
        trim.CommandText = "DELETE FROM eq_snapshots WHERE id NOT IN (SELECT id FROM eq_snapshots ORDER BY id DESC LIMIT 100);";
        await trim.ExecuteNonQueryAsync().ConfigureAwait(false);
    });

    public Task<string?> GetLastSnapshotJsonAsync() => WithConnectionAsync(async conn =>
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT params_json FROM eq_snapshots ORDER BY id DESC LIMIT 1;";
        var result = await cmd.ExecuteScalarAsync().ConfigureAwait(false);
        return result as string;
    });

    public Task RecordSessionAsync(string deviceName, int sampleRate, int channels, string? error) => WithConnectionAsync(async conn =>
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "INSERT INTO audio_sessions(started_at,device_name,sample_rate,channels,error) VALUES($t,$d,$sr,$ch,$e);";
        cmd.Parameters.AddWithValue("$t", Iso(DateTime.UtcNow));
        cmd.Parameters.AddWithValue("$d", deviceName ?? string.Empty);
        cmd.Parameters.AddWithValue("$sr", sampleRate);
        cmd.Parameters.AddWithValue("$ch", channels);
        cmd.Parameters.AddWithValue("$e", (object?)error ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync().ConfigureAwait(false);
    });

    public Task<List<string>> GetTableNamesAsync() => WithConnectionAsync(async conn =>
    {
        var list = new List<string>();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT name FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%' ORDER BY name;";
        await using var r = await cmd.ExecuteReaderAsync().ConfigureAwait(false);
        while (await r.ReadAsync().ConfigureAwait(false)) list.Add(r.GetString(0));
        return list;
    });

    // ------------------------------------------------------------------
    // Helpers
    // ------------------------------------------------------------------
    private static async Task ExecAsync(SqliteConnection conn, string sql)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync().ConfigureAwait(false);
    }

    private static async Task<long> ScalarLongAsync(SqliteConnection conn, string sql)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        var value = await cmd.ExecuteScalarAsync().ConfigureAwait(false);
        return value is null or DBNull ? 0 : Convert.ToInt64(value);
    }

    private static string Esc(string s) => s.Replace("'", "''");
    private static string Iso(DateTime dt) => dt.ToUniversalTime().ToString("O");
    private static DateTime ParseIso(string s) => DateTime.TryParse(s, null, System.Globalization.DateTimeStyles.RoundtripKind, out var dt) ? dt : DateTime.UtcNow;

    public void Dispose() => _gate.Dispose();
}
