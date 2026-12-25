using AuroraAudio.Core.Contracts;
using AuroraAudio.Core.Models;
using AuroraAudio.Services;
using AuroraAudio.ViewModels;

namespace AuroraAudio.Tests;

public class ViewModelRuntimeTests
{
    private sealed class FakePresetStore : IPresetStore
    {
        public string DatabasePath => ":memory:";
        public Task InitializeAsync() => Task.CompletedTask;
        public Task<List<Preset>> GetAllAsync() => Task.FromResult(new List<Preset>());
        public Task<Preset?> GetAsync(string id) => Task.FromResult<Preset?>(null);
        public Task UpsertAsync(Preset preset) => Task.CompletedTask;
        public Task DeleteAsync(string id) => Task.CompletedTask;
        public Task<AppSettings> GetSettingsAsync() => Task.FromResult(new AppSettings());
        public Task SaveSettingsAsync(AppSettings settings) => Task.CompletedTask;
        public Task AddLogAsync(LogEntry entry) => Task.CompletedTask;
        public Task<List<LogEntry>> GetRecentLogsAsync(int limit = 80) => Task.FromResult(new List<LogEntry>());
        public Task AddDeviceEventAsync(DeviceEventRecord record) => Task.CompletedTask;
        public Task<List<DeviceEventRecord>> GetRecentDeviceEventsAsync(int limit = 40) => Task.FromResult(new List<DeviceEventRecord>());
        public Task SaveDiagnosticsAsync(IEnumerable<DiagnosticCheck> checks, string overall, string summary) => Task.CompletedTask;
        public Task<List<DiagnosticCheck>> GetLastDiagnosticsAsync() => Task.FromResult(new List<DiagnosticCheck>());
        public Task SaveSnapshotAsync(DspState state, string label) => Task.CompletedTask;
        public Task<string?> GetLastSnapshotJsonAsync() => Task.FromResult<string?>(null);
        public Task RecordSessionAsync(string deviceName, int sampleRate, int channels, string? error) => Task.CompletedTask;
        public Task<List<string>> GetTableNamesAsync() => Task.FromResult(new List<string>());
    }

    private sealed class FakeDeviceService : IDeviceService
    {
        public DeviceSnapshot Snapshot { get; set; } = new() { Supported = true, Devices = new List<AudioDevice>() };
        public event EventHandler? DevicesChanged { add { } remove { } }
        public event EventHandler<string>? RawDeviceEvent { add { } remove { } }
        public Task<DeviceSnapshot> RefreshAsync() => Task.FromResult(Snapshot);
        public void Dispose() { }
    }

    private sealed class FakeEngineService : IAudioEngineService
    {
        public bool IsRunning => Snapshot.IsRunning;
        public EngineSnapshot Snapshot { get; private set; } = EngineSnapshot.Initial;
        public event EventHandler? SnapshotUpdated;
        public Task<bool> StartAsync(CancellationToken cancellationToken = default) => Task.FromResult(true);
        public Task StopAsync() => Task.CompletedTask;
        public void ApplyParams(DspState state) { }
        public void SetFftSize(int fftSize) { }
        public void ResetPeak() { }
        public void Dispose() { }

        public void Publish(EngineSnapshot snapshot)
        {
            Snapshot = snapshot;
            SnapshotUpdated?.Invoke(this, EventArgs.Empty);
        }
    }

    private sealed class FakeDialogs : IUserDialogService
    {
        public bool Confirm(string title, string message) => true;
        public void Alert(string title, string message) { }
        public string? PromptText(string title, string prompt, string initialValue = "", string? hint = null) => initialValue;
        public string? PromptSavePreset(string title, string initialName, out string category, out string description)
        {
            category = "Custom";
            description = string.Empty;
            return initialName;
        }
        public string? OpenJsonFile() => null;
        public string? SaveJsonFile(string suggestedName) => null;
        public string? SaveTextFile(string suggestedName, string filter) => null;
        public void OpenFolder(string path) { }
    }

    private static (AudioSession Session, FakeEngineService Engine, FakeDeviceService Devices, FakePresetStore Store) CreateSession()
    {
        var store = new FakePresetStore();
        var engine = new FakeEngineService();
        var devices = new FakeDeviceService();
        var apo = new ApoStatusService(devices, engine);
        var log = new LogService(store);
        var diagnostics = new DiagnosticService(engine, devices, store, apo, log);
        var session = new AudioSession(store, engine, devices, apo, log, diagnostics);
        return (session, engine, devices, store);
    }

    private static EngineSnapshot RunningSnapshot(float[]? bins = null, string device = "Speaker", bool signal = true) => new()
    {
        IsRunning = true,
        SampleRate = 48000,
        Channels = 2,
        BitsPerSample = 32,
        IsFloat = true,
        FftSize = 4096,
        DeviceName = device,
        SignalActive = signal,
        BinsDb = bins ?? new float[DspConstants.AnalyzerBins],
        PeakDb = -6.0f,
        RmsDb = -12.0f,
        FramesSeen = 96000,
        DspPeakDb = -5.0f,
        DspRmsDb = -11.0f,
        DspFramesProcessed = 96000
    };

    [Fact]
    public void Dashboard_ignores_live_snapshots_while_inactive_and_refreshes_on_activation()
    {
        var (session, engine, _, _) = CreateSession();
        var vm = new DashboardViewModel(session, _ => { });
        Assert.False(vm.IsActive);

        var changed = new List<string>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName ?? string.Empty);

        var bins = new float[DspConstants.AnalyzerBins];
        bins[0] = -24f;
        engine.Publish(RunningSnapshot(bins));

        // Inactive dashboard performs no live work and raises no change notifications.
        Assert.Empty(changed);
        Assert.NotSame(bins, vm.SpectrumBins);
        Assert.False(vm.EngineRunning);

        vm.IsActive = true;
        vm.RefreshFromSession();

        Assert.True(vm.EngineRunning);
        Assert.Same(bins, vm.SpectrumBins);
        Assert.True(vm.IsSignalActive);
        Assert.Equal("Speaker", vm.OutputDeviceName);
        Assert.Contains("48", vm.SampleRateLabel);
        Assert.Contains("32-bit float", vm.BitDepthLabel);
        Assert.Contains("2 channel", vm.ChannelsLabel);
        Assert.NotEmpty(changed);

        // Deactivating again stops snapshot handling.
        vm.IsActive = false;
        changed.Clear();
        var bins2 = new float[DspConstants.AnalyzerBins];
        bins2[3] = -10f;
        engine.Publish(RunningSnapshot(bins2));
        Assert.Empty(changed);
        Assert.Same(bins, vm.SpectrumBins);
        session.Dispose();
    }

    [Fact]
    public void Dashboard_updates_spectrum_more_often_than_labels_and_skips_unchanged_labels()
    {
        var (session, engine, _, _) = CreateSession();
        var vm = new DashboardViewModel(session, _ => { }) { IsActive = true };
        var initial = RunningSnapshot();
        engine.Publish(initial);
        vm.RefreshFromSession();
        Assert.Same(initial.BinsDb, vm.SpectrumBins);

        var changed = new List<string>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName ?? string.Empty);

        Thread.Sleep(60); // past the spectrum interval (33 ms at 30 fps) but inside the 200 ms label throttle
        var bins2 = new float[DspConstants.AnalyzerBins];
        bins2[2] = -18f;
        var updated = RunningSnapshot(bins2);
        engine.Publish(updated);
        Assert.Same(bins2, vm.SpectrumBins);
        Assert.DoesNotContain(nameof(DashboardViewModel.SampleRateLabel), changed);

        Thread.Sleep(230); // label interval elapsed
        changed.Clear();
        var bins3 = new float[DspConstants.AnalyzerBins];
        bins3[4] = -15f;
        var updated2 = RunningSnapshot(bins3, "Speaker"); // same label values as before
        engine.Publish(updated2);
        Assert.Same(bins3, vm.SpectrumBins);
        // Labels are recomputed but identical values must not raise change notifications.
        Assert.DoesNotContain(nameof(DashboardViewModel.Headline), changed);
        Assert.DoesNotContain(nameof(DashboardViewModel.SampleRateLabel), changed);
        Assert.DoesNotContain(nameof(DashboardViewModel.OutputDeviceName), changed);
        Assert.DoesNotContain(nameof(DashboardViewModel.EngineRunning), changed);

        // A changed label does raise exactly when its value changes.
        Thread.Sleep(230);
        changed.Clear();
        engine.Publish(RunningSnapshot(bins3, "Headphones"));
        Assert.Contains(nameof(DashboardViewModel.OutputDeviceName), changed);
        Assert.Equal("Headphones", vm.OutputDeviceName);
        session.Dispose();
    }

    [Fact]
    public void Dashboard_stopping_clears_spectrum_and_reports_stopped_state()
    {
        var (session, engine, _, _) = CreateSession();
        var vm = new DashboardViewModel(session, _ => { }) { IsActive = true };
        var bins = new float[DspConstants.AnalyzerBins];
        bins[0] = -15f;
        engine.Publish(RunningSnapshot(bins));
        vm.RefreshFromSession();
        Assert.Same(bins, vm.SpectrumBins);

        engine.Publish(new EngineSnapshot { IsRunning = false, LastError = 0 });
        vm.RefreshFromSession();
        Assert.False(vm.EngineRunning);
        Assert.NotSame(bins, vm.SpectrumBins);
        Assert.All(vm.SpectrumBins, v => Assert.Equal(0f, v));
        Assert.Equal("Monitor Loopback Tidak Aktif", vm.Headline);
        Assert.Equal("Berhenti", vm.PillText);
        session.Dispose();
    }

    [Fact]
    public async Task MainViewModel_navigation_activates_dashboard_only_while_it_is_the_current_page()
    {
        var (session, _, _, _) = CreateSession();
        var main = new MainViewModel(session, new FakeDialogs(), new StartupRegistrationService());
        Assert.Equal("equalizer", main.CurrentPageKey);
        Assert.False(main.Dashboard.IsActive);

        main.NavigateTo("dashboard");
        Assert.Equal("dashboard", main.CurrentPageKey);
        Assert.True(main.Dashboard.IsActive);
        Assert.Same(main.Dashboard, main.CurrentPage);

        main.NavigateTo("effects");
        Assert.False(main.Dashboard.IsActive);
        Assert.Same(main.Effects, main.CurrentPage);

        main.NavigateTo("dashboard");
        Assert.True(main.Dashboard.IsActive);
        await Task.CompletedTask;
        session.Dispose();
    }

    [Fact]
    public async Task AudioEngineService_after_dispose_refuses_to_start_or_publish()
    {
        var engine = new AudioEngineService();
        engine.Dispose();

        Assert.False(engine.IsRunning);
        Assert.False(await engine.StartAsync());
        engine.ApplyParams(DspState.CreateDefault());
        engine.SetFftSize(2048);
        engine.ResetPeak();
        Assert.False(engine.SharedBlockOpen);

        // Double dispose must be safe.
        engine.Dispose();
        Assert.False(engine.IsRunning);
        Assert.False(await engine.StartAsync());
    }

    [Fact]
    public async Task DeviceService_concurrent_refresh_is_serialized_and_safe_after_dispose()
    {
        var devices = new DeviceService();
        var results = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => devices.RefreshAsync()));
        Assert.All(results, r => Assert.NotNull(r));
        Assert.All(results, r => Assert.True(r.Supported || !string.IsNullOrEmpty(r.Error)));
        var beforeDispose = devices.Snapshot;

        devices.Dispose();
        var afterDispose = await devices.RefreshAsync();
        Assert.Same(beforeDispose, afterDispose);

        // Double dispose must be safe.
        devices.Dispose();
    }
}
