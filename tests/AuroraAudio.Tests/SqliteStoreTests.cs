using System.Text.Json;
using AuroraAudio.Core.Models;
using AuroraAudio.Core.Native;
using AuroraAudio.Infrastructure;
using Microsoft.Data.Sqlite;

namespace AuroraAudio.Tests;

public sealed class SqliteStoreTests : IDisposable
{
    private readonly string _dir;
    private readonly string _dbPath;

    public SqliteStoreTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "aurora-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _dbPath = Path.Combine(_dir, "test.db");
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_dir, recursive: true); } catch { /* best-effort cleanup */ }
    }

    private SqlitePresetStore NewStore() => new(_dbPath);

    private static readonly string[] ExpectedTables =
    {
        "app_settings", "audio_sessions", "device_events", "devices", "diagnostics",
        "eq_snapshots", "headphone_profiles", "logs", "presets", "schema_migrations"
    };

    [Fact]
    public async Task Initialize_creates_exactly_ten_application_tables()
    {
        using var store = NewStore();
        await store.InitializeAsync();

        var tables = await store.GetTableNamesAsync();
        Assert.Equal(ExpectedTables, tables.OrderBy(t => t, StringComparer.Ordinal).ToArray());
        Assert.NotEmpty(store.MigrationLog);
    }

    [Fact]
    public async Task Initialize_seeds_twelve_factory_presets_and_default_settings()
    {
        using var store = NewStore();
        await store.InitializeAsync();

        var presets = await store.GetAllAsync();
        Assert.Equal(12, presets.Count);
        Assert.All(presets, p => Assert.True(p.IsFactory));
        Assert.Equal(BuiltInPresets.CreateAll().Select(p => p.Id).OrderBy(x => x), presets.Select(p => p.Id).OrderBy(x => x));
        Assert.Equal("Flat", presets[0].Name);
        Assert.Equal("Vocal Clarity", presets[1].Name);

        var vocal = presets.Single(p => p.Id == "factory-vocal-clarity");
        Assert.Equal(-1.0, vocal.Params.PreampDb);
        Assert.Equal(new[] { 0.9, 4.0, 1.4, -1.1, 0.2, 0.4, -0.6, 1.6, 4.2, 1.5 }, vocal.Params.GraphicGains.Take(10).ToArray());
        Assert.Equal(3, vocal.Params.ParametricFilters.Count);
        Assert.Equal(AuroraFilterType.HighPass, vocal.Params.ParametricFilters[0].Type);

        var settings = await store.GetSettingsAsync();
        Assert.Equal("light", settings.Theme);
        Assert.Equal("id", settings.Language);
        Assert.Equal("Hi-Res Quality", settings.AudioMode);
        Assert.Equal(4096, settings.FftSize);
        Assert.Equal(30, settings.UiFps);
        Assert.Equal("balanced", settings.HeadphoneProfileId);
        Assert.True(settings.HeadphoneEnabled);
        Assert.Equal("factory-vocal-clarity", settings.LastPresetId);
        Assert.False(settings.StartWithWindows);
        Assert.False(settings.MinimizeToTray);
        Assert.False(settings.StartMinimized);
    }

    [Fact]
    public async Task Initialize_is_idempotent_and_preserves_user_data()
    {
        using (var first = NewStore())
        {
            await first.InitializeAsync();
            var settings = await first.GetSettingsAsync();
            settings.Theme = "dark";
            settings.FftSize = 1024;
            await first.SaveSettingsAsync(settings);

            var custom = new Preset
            {
                Id = "user-keep-me",
                Name = "My Tuning",
                Category = "Music",
                Description = "Custom",
                IsCustom = true,
                SortOrder = 100,
                Params = DspState.CreateDefault()
            };
            custom.Params.GraphicGains[1] = 3.25;
            await first.UpsertAsync(custom);
        }

        using (var second = NewStore())
        {
            await second.InitializeAsync();
            var presets = await second.GetAllAsync();
            Assert.Equal(13, presets.Count);
            Assert.Single(presets, p => p.Id == "user-keep-me");
            var settings = await second.GetSettingsAsync();
            Assert.Equal("dark", settings.Theme);
            Assert.Equal(1024, settings.FftSize);
            Assert.Equal("factory-vocal-clarity", settings.LastPresetId);
        }
    }

    [Fact]
    public async Task Settings_roundtrip_all_fields()
    {
        using var store = NewStore();
        await store.InitializeAsync();

        var original = new AppSettings
        {
            Theme = "dark",
            Language = "en",
            StartWithWindows = true,
            MinimizeToTray = true,
            StartMinimized = true,
            AudioMode = "Responsif",
            FftSize = 1024,
            UiFps = 15,
            HeadphoneProfileId = "studio",
            HeadphoneEnabled = false,
            PresetFilter = "favorites",
            LastPresetId = "factory-rock"
        };
        await store.SaveSettingsAsync(original);

        var loaded = await store.GetSettingsAsync();
        Assert.Equal(original.Theme, loaded.Theme);
        Assert.Equal(original.Language, loaded.Language);
        Assert.Equal(original.StartWithWindows, loaded.StartWithWindows);
        Assert.Equal(original.MinimizeToTray, loaded.MinimizeToTray);
        Assert.Equal(original.StartMinimized, loaded.StartMinimized);
        Assert.Equal(original.AudioMode, loaded.AudioMode);
        Assert.Equal(original.FftSize, loaded.FftSize);
        Assert.Equal(original.UiFps, loaded.UiFps);
        Assert.Equal(original.HeadphoneProfileId, loaded.HeadphoneProfileId);
        Assert.Equal(original.HeadphoneEnabled, loaded.HeadphoneEnabled);
        Assert.Equal(original.PresetFilter, loaded.PresetFilter);
        Assert.Equal(original.LastPresetId, loaded.LastPresetId);
    }

    [Fact]
    public async Task Custom_preset_crud_roundtrips_full_dsp_state()
    {
        using var store = NewStore();
        await store.InitializeAsync();

        var state = DspState.CreateDefault();
        state.GraphicBandCount = 31;
        for (int i = 0; i < 31; i++) state.GraphicGains[i] = -12.0 + i * 0.75;
        state.PreampDb = -4.5;
        state.ParametricFilters.Add(new FilterData { Type = AuroraFilterType.HighPass, FrequencyHz = 65, GainDb = 0, Q = 0.707 });
        state.ParametricFilters.Add(new FilterData { Type = AuroraFilterType.Peak, FrequencyHz = 3200, GainDb = 2.5, Q = 1.4 });
        state.BassBoostEnabled = true;
        state.BassBoostGainDb = 7.5;
        state.CompressorEnabled = true;
        state.CompRatio = 3.5;
        state.LimiterEnabled = true;
        state.LimiterCeilingDb = -1.5;
        state.StereoEnabled = true;
        state.StereoWidth = 1.25;
        state.CrossfeedEnabled = true;
        state.SurroundEnabled = true;
        state.LoudnessEnabled = true;
        state.LoudnessTargetDb = -22;

        var preset = new Preset
        {
            Id = "user-roundtrip",
            Name = "Roundtrip",
            Category = "Gaming",
            Description = "Full state",
            IsFactory = false,
            IsCustom = true,
            IsFavorite = true,
            SortOrder = 120,
            Params = state,
            CreatedAt = new DateTime(2026, 5, 1, 10, 0, 0, DateTimeKind.Utc),
            UpdatedAt = new DateTime(2026, 5, 2, 11, 30, 0, DateTimeKind.Utc)
        };
        await store.UpsertAsync(preset);

        var loaded = await store.GetAsync("user-roundtrip");
        Assert.NotNull(loaded);
        Assert.Equal(preset.Name, loaded!.Name);
        Assert.Equal(preset.Category, loaded.Category);
        Assert.Equal(preset.Description, loaded.Description);
        Assert.True(loaded.IsCustom);
        Assert.True(loaded.IsFavorite);
        Assert.False(loaded.IsFactory);
        Assert.Equal(120, loaded.SortOrder);
        Assert.Equal(31, loaded.Params.GraphicBandCount);
        Assert.Equal(state.GraphicGains, loaded.Params.GraphicGains);
        Assert.Equal(-4.5, loaded.Params.PreampDb);
        Assert.Equal(2, loaded.Params.ParametricFilters.Count);
        Assert.Equal(65, loaded.Params.ParametricFilters[0].FrequencyHz);
        Assert.Equal(2.5, loaded.Params.ParametricFilters[1].GainDb);
        Assert.True(loaded.Params.BassBoostEnabled);
        Assert.Equal(7.5, loaded.Params.BassBoostGainDb);
        Assert.Equal(3.5, loaded.Params.CompRatio);
        Assert.Equal(-1.5, loaded.Params.LimiterCeilingDb);
        Assert.Equal(1.25, loaded.Params.StereoWidth);
        Assert.True(loaded.Params.CrossfeedEnabled);
        Assert.True(loaded.Params.SurroundEnabled);
        Assert.Equal(-22, loaded.Params.LoudnessTargetDb);

        // Update in place (same id) keeps a single row.
        loaded.Name = "Roundtrip v2";
        loaded.Params.PreampDb = -1.0;
        loaded.Params.GraphicGains[0] = 5.0;
        await store.UpsertAsync(loaded);
        var updated = await store.GetAsync("user-roundtrip");
        Assert.Equal("Roundtrip v2", updated!.Name);
        Assert.Equal(-1.0, updated.Params.PreampDb);
        Assert.Equal(5.0, updated.Params.GraphicGains[0]);
        Assert.Equal(13, (await store.GetAllAsync()).Count);

        await store.DeleteAsync("user-roundtrip");
        Assert.Null(await store.GetAsync("user-roundtrip"));
        Assert.Equal(12, (await store.GetAllAsync()).Count);
    }

    [Fact]
    public async Task Factory_presets_cannot_be_deleted_and_unknown_get_returns_null()
    {
        using var store = NewStore();
        await store.InitializeAsync();

        await store.DeleteAsync("factory-flat");
        Assert.NotNull(await store.GetAsync("factory-flat"));
        Assert.Null(await store.GetAsync("does-not-exist"));
    }

    [Fact]
    public async Task Logs_are_bounded_by_limit_and_newest_first()
    {
        using var store = NewStore();
        await store.InitializeAsync();
        var baseTime = new DateTime(2026, 6, 1, 8, 0, 0, DateTimeKind.Utc);
        for (int i = 0; i < 5; i++)
        {
            await store.AddLogAsync(new LogEntry
            {
                Timestamp = baseTime.AddSeconds(i),
                Level = i == 4 ? "WARN" : "INFO",
                Source = "Test",
                Message = $"message-{i}"
            });
        }

        var all = await store.GetRecentLogsAsync(80);
        Assert.Equal(5, all.Count);
        Assert.Equal("message-4", all[0].Message);
        Assert.Equal("WARN", all[0].Level);
        Assert.Equal("Test", all[0].Source);
        Assert.Equal(baseTime.AddSeconds(4), all[0].Timestamp);
        Assert.Equal(baseTime, all[4].Timestamp);

        var limited = await store.GetRecentLogsAsync(2);
        Assert.Equal(new[] { "message-4", "message-3" }, limited.Select(l => l.Message).ToArray());
    }

    [Fact]
    public async Task Device_events_roundtrip_newest_first()
    {
        using var store = NewStore();
        await store.InitializeAsync();

        await store.AddDeviceEventAsync(new DeviceEventRecord
        {
            EventType = "created", DeviceId = "dev-1", Message = "Added", Timestamp = new DateTime(2026, 6, 1, 9, 0, 0, DateTimeKind.Utc)
        });
        await store.AddDeviceEventAsync(new DeviceEventRecord
        {
            EventType = "removed", DeviceId = "dev-2", Message = "Removed"
        });

        var events = await store.GetRecentDeviceEventsAsync(10);
        Assert.Equal(2, events.Count);
        Assert.Equal("removed", events[0].EventType);
        Assert.Equal("dev-2", events[0].DeviceId);
        Assert.Equal("created", events[1].EventType);
        Assert.Equal("Added", events[1].Message);
    }

    [Fact]
    public async Task Diagnostics_save_replaces_previous_run()
    {
        using var store = NewStore();
        await store.InitializeAsync();

        await store.SaveDiagnosticsAsync(new[]
        {
            new DiagnosticCheck { Name = "A", Status = DiagnosticStatus.Normal, Detail = "ok" },
            new DiagnosticCheck { Name = "B", Status = DiagnosticStatus.Warning, Detail = "warn" }
        }, "Warning", "first");
        var first = await store.GetLastDiagnosticsAsync();
        Assert.Equal(2, first.Count);
        Assert.Equal("A", first[0].Name);
        Assert.True(first[0].IsNormal);
        Assert.True(first[1].IsWarning);

        await store.SaveDiagnosticsAsync(new[]
        {
            new DiagnosticCheck { Name = "C", Status = DiagnosticStatus.NotAvailable, Detail = "n/a" }
        }, "Not Available", "second");
        var second = await store.GetLastDiagnosticsAsync();
        var only = Assert.Single(second);
        Assert.Equal("C", only.Name);
        Assert.Equal(DiagnosticStatus.NotAvailable, only.Status);
        Assert.Equal("n/a", only.Detail);
    }

    [Fact]
    public async Task Snapshot_returns_latest_saved_state()
    {
        using var store = NewStore();
        await store.InitializeAsync();
        Assert.Null(await store.GetLastSnapshotJsonAsync());

        var a = DspState.CreateDefault();
        a.PreampDb = -2;
        await store.SaveSnapshotAsync(a, "first");

        var b = DspState.CreateDefault();
        b.PreampDb = 4.5;
        b.GraphicGains[7] = 6;
        await store.SaveSnapshotAsync(b, "second");

        var json = await store.GetLastSnapshotJsonAsync();
        Assert.NotNull(json);
        using var doc = JsonDocument.Parse(json!);
        Assert.Equal(4.5, doc.RootElement.GetProperty("PreampDb").GetDouble(), 6);
        Assert.Equal(6, doc.RootElement.GetProperty("GraphicGains")[7].GetDouble(), 6);
    }

    [Fact]
    public async Task Record_session_inserts_rows_with_error_nullable()
    {
        using var store = NewStore();
        await store.InitializeAsync();

        await store.RecordSessionAsync("Speakers", 48000, 2, null);
        await store.RecordSessionAsync("Headphones", 44100, 2, "device lost");

        await using var conn = new SqliteConnection($"Data Source={_dbPath}");
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT device_name, sample_rate, channels, error FROM audio_sessions ORDER BY id;";
        await using var r = await cmd.ExecuteReaderAsync();
        Assert.True(await r.ReadAsync());
        Assert.Equal("Speakers", r.GetString(0));
        Assert.Equal(48000, r.GetInt32(1));
        Assert.Equal(2, r.GetInt32(2));
        Assert.True(r.IsDBNull(3));
        Assert.True(await r.ReadAsync());
        Assert.Equal("Headphones", r.GetString(0));
        Assert.Equal(44100, r.GetInt32(1));
        Assert.Equal("device lost", r.GetString(3));
        Assert.False(await r.ReadAsync());
    }

    [Fact]
    public async Task Store_serializes_concurrent_writes()
    {
        using var store = NewStore();
        await store.InitializeAsync();

        var tasks = Enumerable.Range(0, 20).Select(i => store.AddLogAsync(new LogEntry
        {
            Level = "INFO", Source = "Parallel", Message = $"p-{i}"
        }));
        await Task.WhenAll(tasks);

        var logs = await store.GetRecentLogsAsync(100);
        Assert.Equal(20, logs.Count(l => l.Source == "Parallel"));
        Assert.Equal(20, logs.Where(l => l.Source == "Parallel").Select(l => l.Message).Distinct().Count());
    }
}
