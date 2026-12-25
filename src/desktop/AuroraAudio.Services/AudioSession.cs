using System.Text.Json;
using AuroraAudio.Core.Contracts;
using AuroraAudio.Core.Models;

namespace AuroraAudio.Services;

/// <summary>
/// Single source of truth for the working DSP state, active preset, persisted
/// settings and audio engine lifecycle shared by all view models.
/// </summary>
public sealed class AudioSession : IDisposable
{
    private readonly IPresetStore _store;
    private readonly IAudioEngineService _engine;
    private readonly IDeviceService _devices;
    private readonly ApoStatusService _apoService;
    private readonly LogService _log;
    private readonly DiagnosticService _diagnostics;
    private readonly SemaphoreSlim _saveGate = new(1, 1);

    public AudioSession(IPresetStore store, IAudioEngineService engine, IDeviceService devices,
        ApoStatusService apoService, LogService log, DiagnosticService diagnostics)
    {
        _store = store;
        _engine = engine;
        _devices = devices;
        _apoService = apoService;
        _log = log;
        _diagnostics = diagnostics;
    }

    public IPresetStore Store => _store;
    public IAudioEngineService Engine => _engine;
    public IDeviceService Devices => _devices;
    public LogService Log => _log;
    public DiagnosticService Diagnostics => _diagnostics;
    public ApoStatusService ApoService => _apoService;

    public AppSettings Settings { get; private set; } = new();
    public DspState Working { get; private set; } = DspState.CreateDefault();
    public List<Preset> Presets { get; private set; } = new();
    public Preset? CurrentPreset { get; private set; }
    public bool IsDirty { get; private set; }
    public bool EngineStartAttempted { get; private set; }
    public bool EngineStartSucceeded { get; private set; }
    public bool IsInitialized { get; private set; }
    public string InitializeError { get; private set; } = string.Empty;
    public ApoRegistrationStatus ApoStatus { get; private set; } = new();

    /// <summary>Raised whenever the effective DSP state changes (working copy).</summary>
    public event EventHandler? StateChanged;
    /// <summary>Raised when dirty flag, active preset or presets list changes.</summary>
    public event EventHandler? PresetStateChanged;
    public event EventHandler? PresetsChanged;
    public event EventHandler? SettingsChanged;
    public event EventHandler? DevicesChanged;
    public event EventHandler? ApoStatusChanged;
    public event EventHandler<string>? Toast;

    public string CurrentPresetName => CurrentPreset?.Name ?? "No Preset";
    public int SampleRate => _engine.Snapshot.SampleRate > 0 ? _engine.Snapshot.SampleRate : 48000;
    public HeadphoneProfile CurrentHeadphoneProfile => HeadphoneProfiles.Find(Settings.HeadphoneProfileId);

    public async Task InitializeAsync()
    {
        try
        {
            await _store.InitializeAsync().ConfigureAwait(false);
            Settings = await _store.GetSettingsAsync().ConfigureAwait(false);
            Presets = await _store.GetAllAsync().ConfigureAwait(false);
            if (Presets.Count == 0)
            {
                // Extremely defensive: seed was supposed to run in InitializeAsync.
                foreach (var p in BuiltInPresets.CreateAll()) await _store.UpsertAsync(p).ConfigureAwait(false);
                Presets = await _store.GetAllAsync().ConfigureAwait(false);
            }

            Working = DspState.CreateDefault();
            var preset = Presets.FirstOrDefault(p => p.Id == Settings.LastPresetId) ?? Presets.FirstOrDefault();
            if (preset != null)
            {
                ApplyPresetToWorking(preset);
                CurrentPreset = preset;
            }
            CurrentPreset ??= Presets.FirstOrDefault();
            IsDirty = false;

            _devices.RawDeviceEvent += OnRawDeviceEvent;
            _devices.DevicesChanged += (_, _) =>
            {
                RefreshApoStatus();
                DevicesChanged?.Invoke(this, EventArgs.Empty);
            };

            await _devices.RefreshAsync().ConfigureAwait(false);

            _engine.ApplyParams(Working);
            _engine.SetFftSize(Settings.FftSize);
            // Refresh after ApplyParams so the shared-block state reflects reality.
            RefreshApoStatus();

            EngineStartAttempted = true;
            EngineStartSucceeded = await _engine.StartAsync().ConfigureAwait(false);
            if (EngineStartSucceeded)
            {
                var snap = _engine.Snapshot;
                _log.Info("Engine", $"Monitor aktif: {snap.DeviceName} @ {snap.SampleRate} Hz, {snap.Channels} ch, {snap.BitDepthLabel}, FFT {snap.FftSize}.");
                await _store.RecordSessionAsync(snap.DeviceName, snap.SampleRate, snap.Channels, null).ConfigureAwait(false);
            }
            else
            {
                var snap = _engine.Snapshot;
                _log.Error("Engine", $"Monitor loopback gagal dimulai (kode 0x{snap.LastError:X8}).");
                await _store.RecordSessionAsync(snap.DeviceName, snap.SampleRate, snap.Channels,
                    $"start failed 0x{snap.LastError:X8}").ConfigureAwait(false);
            }
            _log.Info("App", $"Sesi dimulai dengan preset '{CurrentPresetName}'. Mode audio: {Settings.AudioMode}.");
            IsInitialized = true;
        }
        catch (Exception ex)
        {
            InitializeError = ex.Message;
            _log.Error("App", $"Inisialisasi gagal: {ex.Message}");
            IsInitialized = true;
        }
    }

    private void OnRawDeviceEvent(object? sender, string message)
    {
        _log.Info("Devices", message);
        var evtType = message.Contains("Added") ? "Added" : message.Contains("Removed") ? "Removed" : message.Contains("Default") ? "DefaultChanged" : "Changed";
        _ = _store.AddDeviceEventAsync(new DeviceEventRecord
        {
            EventType = evtType,
            DeviceId = message,
            Message = message
        });
    }

    private void ApplyPresetToWorking(Preset preset)
    {
        bool hpEnabled = Settings.HeadphoneEnabled;
        Working.CopyPresetFieldsFrom(preset.Params);
        // Preserve inactive graphic band gains beyond count; fine.
        HeadphoneProfiles.ApplyTo(Working, CurrentHeadphoneProfile, hpEnabled);
    }

    public void Notify(string message)
    {
        if (!string.IsNullOrWhiteSpace(message)) Toast?.Invoke(this, message);
    }

    public void RefreshApoStatus()
    {
        ApoStatus = _apoService.Check();
        ApoStatusChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Mutates the working state, republishes DSP params immediately and marks preset dirty.</summary>
    public void Mutate(Action<DspState> mutation, bool markDirty = true)
    {
        mutation(Working);
        if (markDirty && !IsDirty)
        {
            IsDirty = true;
            PresetStateChanged?.Invoke(this, EventArgs.Empty);
        }
        PublishWorking();
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public void PublishWorking()
    {
        _engine.ApplyParams(Working);
    }

    public async Task SelectPresetAsync(string id, bool apply = true)
    {
        var preset = Presets.FirstOrDefault(p => p.Id == id);
        if (preset == null) return;
        CurrentPreset = preset;
        if (apply)
        {
            ApplyPresetToWorking(preset);
            IsDirty = false;
            PublishWorking();
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
        Settings.LastPresetId = id;
        PresetStateChanged?.Invoke(this, EventArgs.Empty);
        try { await _store.SaveSettingsAsync(Settings).ConfigureAwait(false); } catch { }
        if (apply) Toast?.Invoke(this, $"Preset '{preset.Name}' diterapkan.");
    }

    public async Task ResetWorkingAsync()
    {
        var preset = CurrentPreset != null ? await _store.GetAsync(CurrentPreset.Id).ConfigureAwait(false) ?? CurrentPreset : null;
        if (preset == null) return;
        CurrentPreset = preset;
        ApplyPresetToWorking(preset);
        IsDirty = false;
        PublishWorking();
        StateChanged?.Invoke(this, EventArgs.Empty);
        PresetStateChanged?.Invoke(this, EventArgs.Empty);
        Toast?.Invoke(this, $"Perubahan direset ke preset '{preset.Name}'.");
    }

    public async Task<bool> SaveCurrentPresetAsync()
    {
        if (CurrentPreset == null) return false;
        await _saveGate.WaitAsync().ConfigureAwait(false);
        try
        {
            var preset = CurrentPreset.Clone();
            var stored = DspState.CreateDefault();
            stored.CopyPresetFieldsFrom(Working);
            preset.Params = stored;
            preset.UpdatedAt = DateTime.UtcNow;
            await _store.UpsertAsync(preset).ConfigureAwait(false);
            await _store.SaveSnapshotAsync(stored, $"save:{preset.Name}").ConfigureAwait(false);
            CurrentPreset = preset;
            Presets = await _store.GetAllAsync().ConfigureAwait(false);
            IsDirty = false;
            PresetStateChanged?.Invoke(this, EventArgs.Empty);
            PresetsChanged?.Invoke(this, EventArgs.Empty);
            _log.Info("Presets", $"Preset '{preset.Name}' disimpan.");
            Toast?.Invoke(this, $"Preset '{preset.Name}' disimpan.");
            return true;
        }
        catch (Exception ex)
        {
            _log.Error("Presets", $"Gagal menyimpan preset: {ex.Message}");
            Toast?.Invoke(this, $"Gagal menyimpan preset: {ex.Message}");
            return false;
        }
        finally
        {
            _saveGate.Release();
        }
    }

    public async Task<Preset?> SaveAsNewPresetAsync(string name, string category, string description)
    {
        if (string.IsNullOrWhiteSpace(name)) name = "Preset Kustom";
        name = name.Trim();
        // Ensure unique name among user presets.
        var baseName = name;
        int suffix = 2;
        while (Presets.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            name = $"{baseName} {suffix++}";
        }
        var stored = DspState.CreateDefault();
        stored.CopyPresetFieldsFrom(Working);
        var now = DateTime.UtcNow;
        var preset = new Preset
        {
            Id = "user-" + Guid.NewGuid().ToString("N"),
            Name = name,
            Category = string.IsNullOrWhiteSpace(category) ? "Music" : category,
            Description = description ?? string.Empty,
            IsFactory = false,
            IsCustom = true,
            SortOrder = 100 + Presets.Count(p => p.IsCustom),
            Params = stored,
            CreatedAt = now,
            UpdatedAt = now
        };
        await _store.UpsertAsync(preset).ConfigureAwait(false);
        CurrentPreset = preset;
        IsDirty = false;
        Settings.LastPresetId = preset.Id;
        Presets = await _store.GetAllAsync().ConfigureAwait(false);
        try { await _store.SaveSettingsAsync(Settings).ConfigureAwait(false); } catch { }
        PresetsChanged?.Invoke(this, EventArgs.Empty);
        PresetStateChanged?.Invoke(this, EventArgs.Empty);
        _log.Info("Presets", $"Preset kustom '{preset.Name}' dibuat.");
        Toast?.Invoke(this, $"Preset '{preset.Name}' disimpan.");
        return preset;
    }

    public async Task ToggleFavoriteAsync(string id)
    {
        var preset = Presets.FirstOrDefault(p => p.Id == id);
        if (preset == null) return;
        preset.IsFavorite = !preset.IsFavorite;
        await _store.UpsertAsync(preset).ConfigureAwait(false);
        Presets = await _store.GetAllAsync().ConfigureAwait(false);
        if (CurrentPreset?.Id == id) CurrentPreset = Presets.FirstOrDefault(p => p.Id == id);
        PresetsChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task DeleteCustomPresetAsync(string id)
    {
        var preset = Presets.FirstOrDefault(p => p.Id == id);
        if (preset == null || preset.IsFactory || !preset.IsCustom) return;
        await _store.DeleteAsync(id).ConfigureAwait(false);
        Presets = await _store.GetAllAsync().ConfigureAwait(false);
        if (CurrentPreset?.Id == id)
        {
            var next = Presets.FirstOrDefault();
            if (next != null) await SelectPresetAsync(next.Id).ConfigureAwait(false);
        }
        PresetsChanged?.Invoke(this, EventArgs.Empty);
        PresetStateChanged?.Invoke(this, EventArgs.Empty);
        _log.Info("Presets", $"Preset kustom '{preset.Name}' dihapus.");
        Toast?.Invoke(this, $"Preset '{preset.Name}' dihapus.");
    }

    public async Task RestoreFactoryDefaultsAsync()
    {
        foreach (var built in BuiltInPresets.CreateAll())
        {
            var stored = DspState.CreateDefault();
            stored.CopyPresetFieldsFrom(built.Params);
            built.Params = stored;
            await _store.UpsertAsync(built).ConfigureAwait(false);
        }
        Presets = await _store.GetAllAsync().ConfigureAwait(false);
        var cur = Presets.FirstOrDefault(p => p.Id == CurrentPreset?.Id) ?? Presets.FirstOrDefault();
        if (cur != null)
        {
            CurrentPreset = cur;
            ApplyPresetToWorking(cur);
            IsDirty = false;
            PublishWorking();
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
        PresetsChanged?.Invoke(this, EventArgs.Empty);
        PresetStateChanged?.Invoke(this, EventArgs.Empty);
        _log.Info("Presets", "Semua preset bawaan dipulihkan ke nilai pabrik.");
        Toast?.Invoke(this, "12 preset bawaan dipulihkan.");
    }

    public async Task ReloadPresetsAsync()
    {
        Presets = await _store.GetAllAsync().ConfigureAwait(false);
        var cur = Presets.FirstOrDefault(p => p.Id == CurrentPreset?.Id);
        if (cur != null) CurrentPreset = cur;
        PresetsChanged?.Invoke(this, EventArgs.Empty);
        PresetStateChanged?.Invoke(this, EventArgs.Empty);
    }

    // ------------------- Headphone correction -------------------
    public void SetHeadphoneProfile(string profileId, bool enabled, bool apply = true)
    {
        var profile = HeadphoneProfiles.Find(profileId);
        Settings.HeadphoneProfileId = profile.Id;
        Settings.HeadphoneEnabled = enabled;
        if (apply)
        {
            HeadphoneProfiles.ApplyTo(Working, profile, enabled);
            PublishWorking();
            StateChanged?.Invoke(this, EventArgs.Empty);
            PresetStateChanged?.Invoke(this, EventArgs.Empty);
        }
        _ = PersistSettingsSafeAsync();
    }

    // ------------------- Quick effect toggles -------------------
    public void ToggleBassBoost() => Mutate(s => s.BassBoostEnabled = !s.BassBoostEnabled);
    public void ToggleLoudness() => Mutate(s => s.LoudnessEnabled = !s.LoudnessEnabled);
    public void ToggleSurround() => Mutate(s => s.SurroundEnabled = !s.SurroundEnabled);
    public void ToggleLimiter() => Mutate(s => s.LimiterEnabled = !s.LimiterEnabled);

    // ------------------- Settings -------------------
    public async Task UpdateSettingsAsync(Action<AppSettings> mutate, bool applyAudio = true)
    {
        mutate(Settings);
        if (applyAudio)
        {
            _engine.SetFftSize(Settings.FftSize);
            _engine.ApplyParams(Working);
        }
        await PersistSettingsSafeAsync().ConfigureAwait(false);
        SettingsChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task PersistSettingsSafeAsync()
    {
        try { await _store.SaveSettingsAsync(Settings).ConfigureAwait(false); }
        catch (Exception ex) { _log.Warn("Settings", $"Gagal menyimpan pengaturan: {ex.Message}"); }
    }

    public void Dispose()
    {
        try
        {
            _engine.ApplyParams(Working);
            _devices.RawDeviceEvent -= OnRawDeviceEvent;
        }
        catch { }
        _engine.Dispose();
        _devices.Dispose();
    }
}
