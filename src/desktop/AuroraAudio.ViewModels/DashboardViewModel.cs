using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using AuroraAudio.Core.Contracts;
using AuroraAudio.Core.Models;
using AuroraAudio.Services;

namespace AuroraAudio.ViewModels;

public sealed class DashboardStatusItem : INotifyPropertyChanged
{
    private string _name = string.Empty;
    private string _detail = string.Empty;
    private string _status = DiagnosticStatus.NotAvailable;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Name => _name;
    public string Detail => _detail;
    public string Status => _status;
    public bool IsNormal => _status == DiagnosticStatus.Normal;
    public bool IsWarning => _status == DiagnosticStatus.Warning;
    public bool IsError => _status == DiagnosticStatus.Error;
    public bool IsNeutral => !IsNormal && !IsWarning && !IsError;

    /// <summary>Updates the row in place so the items control is not rebuilt on every refresh.</summary>
    internal bool Update(string name, string detail, string status)
    {
        bool changed = false;
        if (_name != name) { _name = name; Raise(nameof(Name)); changed = true; }
        if (_status != status)
        {
            _status = status;
            Raise(nameof(Status));
            Raise(nameof(IsNormal));
            Raise(nameof(IsWarning));
            Raise(nameof(IsError));
            Raise(nameof(IsNeutral));
            changed = true;
        }
        if (_detail != detail) { _detail = detail; Raise(nameof(Detail)); changed = true; }
        return changed;
    }

    private void Raise([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class DashboardViewModel : PageViewModelBase
{
    private const int FlagLabels = 1;
    private const int FlagSpectrum = 2;
    private const double LabelIntervalSeconds = 0.2; // ~5 Hz for text labels
    private static readonly float[] SilentBins = new float[DspConstants.AnalyzerBins];

    private readonly AudioSession _session;
    private readonly Action<string> _navigate;

    // Throttling / coalescing state shared between the poll thread and the UI thread.
    private volatile bool _isActive;
    private long _lastSpectrumTick;
    private long _lastLabelsTick;
    private int _pendingFlags;
    private int _updateQueued;
    private EngineSnapshot? _pendingSnapshot;

    private float[] _spectrumBins = SilentBins;

    // Cached session-derived labels (compared before raising).
    private string _apoStatusLabel = "Not Available";
    private string _activePresetName = "Belum ada preset.";
    private string _activePresetDetail = "Belum ada preset.";
    private string _deviceCountText = "Belum tersedia.";

    private bool _engineRunning;
    private bool _engineError;
    private bool _isSignalActive;
    private string _outputDeviceName = "Belum tersedia.";
    private string _sampleRateLabel = "Belum tersedia.";
    private string _bitDepthLabel = "Belum tersedia.";
    private string _channelsLabel = "Belum tersedia.";
    private string _fftSizeLabel = "Belum tersedia.";
    private string _latencyLabel = "Belum tersedia.";
    private string _latencySubtext = "WASAPI shared mode tidak mengekspos latency aktual.";
    private string _cpuLabel = "Belum tersedia.";
    private string _cpuSubtext = "CPU proses (dinormalisasi jumlah core).";
    private string _peakLabel = "Belum tersedia.";
    private string _rmsLabel = "Belum tersedia.";
    private string _framesLabel = "Belum tersedia.";
    private string _dspFramesLabel = "Belum tersedia.";
    private string _clippedLabel = "Belum tersedia.";
    private string _engineErrorText = string.Empty;
    private string _defaultPeriodText = "Belum tersedia.";

    public DashboardViewModel(AudioSession session, Action<string> navigate)
    {
        _session = session;
        _navigate = navigate;
        _session.Engine.SnapshotUpdated += OnEngineSnapshot;
        _session.StateChanged += (_, _) => OnSessionChanged();
        _session.PresetStateChanged += (_, _) => OnSessionChanged();
        _session.ApoStatusChanged += (_, _) => OnSessionChanged();
        _session.DevicesChanged += (_, _) => OnSessionChanged();

        StartEngineCommand = new AsyncRelayCommand(StartAsync, () => !_session.Engine.IsRunning && !_session.Engine.Snapshot.IsRunning);
        StopEngineCommand = new AsyncRelayCommand(StopAsync, () => _session.Engine.IsRunning);
        NavigateCommand = new RelayCommand(p => { if (p is string key) _navigate(key); });

        RefreshFromSession();
    }

    public AsyncRelayCommand StartEngineCommand { get; }
    public AsyncRelayCommand StopEngineCommand { get; }
    public RelayCommand NavigateCommand { get; }

    /// <summary>
    /// True only while the Dashboard page is the current page. Live snapshot work is skipped
    /// when inactive; navigating back calls RefreshFromSession().
    /// </summary>
    public bool IsActive
    {
        get => _isActive;
        set
        {
            if (_isActive == value) return;
            _isActive = value;
            if (value) ResetThrottleTicks();
        }
    }

    public ObservableCollection<DashboardStatusItem> StatusItems { get; } = new();
    public float[] SpectrumBins
    {
        get => _spectrumBins;
        private set
        {
            if (ReferenceEquals(_spectrumBins, value)) return;
            _spectrumBins = value;
            RaisePropertyChanged();
        }
    }

    public bool EngineRunning
    {
        get => _engineRunning;
        private set
        {
            if (!SetProperty(ref _engineRunning, value)) return;
            RaisePropertyChanged(nameof(Headline));
            RaisePropertyChanged(nameof(Subtext));
            RaisePropertyChanged(nameof(PillText));
            RaisePropertyChanged(nameof(SignalText));
            RaisePropertyChanged(nameof(EnginePillDetail));
            StartEngineCommand?.RaiseCanExecuteChanged();
            StopEngineCommand?.RaiseCanExecuteChanged();
        }
    }

    public bool EngineError
    {
        get => _engineError;
        private set
        {
            if (!SetProperty(ref _engineError, value)) return;
            RaisePropertyChanged(nameof(Headline));
            RaisePropertyChanged(nameof(PillText));
            RaisePropertyChanged(nameof(EnginePillDetail));
        }
    }

    public string Headline => EngineRunning ? "Monitor Loopback Aktif" : (EngineError ? "Monitor Loopback Gagal" : "Monitor Loopback Tidak Aktif");
    public string Subtext => EngineRunning
        ? "Audio output disalin ke DSP + analyzer secara real-time. Pemrosesan system-wide (APO) belum aktif."
        : "Jalankan monitor untuk membaca sample rate dan spektrum nyata dari endpoint default.";
    public string PillText => EngineRunning ? "Aktif" : (EngineError ? "Error" : "Berhenti");

    public string OutputDeviceName { get => _outputDeviceName; private set => SetProperty(ref _outputDeviceName, value); }
    public string SampleRateLabel { get => _sampleRateLabel; private set => SetProperty(ref _sampleRateLabel, value); }
    public string BitDepthLabel { get => _bitDepthLabel; private set => SetProperty(ref _bitDepthLabel, value); }
    public string ChannelsLabel { get => _channelsLabel; private set => SetProperty(ref _channelsLabel, value); }
    public string FftSizeLabel { get => _fftSizeLabel; private set => SetProperty(ref _fftSizeLabel, value); }
    public string LatencyLabel { get => _latencyLabel; private set => SetProperty(ref _latencyLabel, value); }
    public string LatencySubtext { get => _latencySubtext; private set => SetProperty(ref _latencySubtext, value); }
    public string CpuLabel { get => _cpuLabel; private set => SetProperty(ref _cpuLabel, value); }
    public string CpuSubtext { get => _cpuSubtext; private set => SetProperty(ref _cpuSubtext, value); }
    public string PeakLabel { get => _peakLabel; private set => SetProperty(ref _peakLabel, value); }
    public string RmsLabel { get => _rmsLabel; private set => SetProperty(ref _rmsLabel, value); }
    public string FramesLabel { get => _framesLabel; private set => SetProperty(ref _framesLabel, value); }
    public string DspFramesLabel { get => _dspFramesLabel; private set => SetProperty(ref _dspFramesLabel, value); }
    public string ClippedLabel { get => _clippedLabel; private set => SetProperty(ref _clippedLabel, value); }

    public bool IsSignalActive
    {
        get => _isSignalActive;
        private set
        {
            if (SetProperty(ref _isSignalActive, value)) RaisePropertyChanged(nameof(SignalText));
        }
    }

    public string SignalText => EngineRunning ? (IsSignalActive ? "Sinyal terdeteksi" : "Senyap / tidak ada sinyal") : "Belum tersedia.";
    public string ApoStatusLabel => _apoStatusLabel;
    public string ActivePresetName => _activePresetName;
    public string ActivePresetDetail => _activePresetDetail;
    public string EngineErrorText { get => _engineErrorText; private set => SetProperty(ref _engineErrorText, value); }
    public string DefaultPeriodText { get => _defaultPeriodText; private set => SetProperty(ref _defaultPeriodText, value); }
    public string DeviceCountText => _deviceCountText;
    public string EnginePillDetail => EngineError ? $"Kode 0x{_session.Engine.Snapshot.LastError:X8}" : $"FFT {_session.Engine.Snapshot.FftSize}";

    /// <summary>Full refresh; called on navigation to Dashboard, on init, and by explicit commands.</summary>
    public override void RefreshFromSession()
    {
        var snap = _session.Engine.Snapshot;
        UpdateLabels(snap);
        SpectrumBins = snap.IsRunning ? snap.BinsDb : SilentBins;
        ResetThrottleTicks();
    }

    private void ResetThrottleTicks()
    {
        var now = Stopwatch.GetTimestamp();
        Interlocked.Exchange(ref _lastLabelsTick, now);
        Interlocked.Exchange(ref _lastSpectrumTick, now);
    }

    private void OnSessionChanged()
    {
        if (!_isActive) return;
        OnUi(() =>
        {
            if (!_isActive) return;
            UpdateLabels(_session.Engine.Snapshot);
        });
    }

    /// <summary>
    /// Runs on the engine poll thread. Spectrum updates follow UiFps; text labels are
    /// throttled to ~5 Hz. UI work is coalesced to at most one pending callback.
    /// </summary>
    private void OnEngineSnapshot(object? sender, EventArgs e)
    {
        if (!_isActive) return;
        var snap = _session.Engine.Snapshot;
        var now = Stopwatch.GetTimestamp();
        double freq = Stopwatch.Frequency;
        int flags = 0;

        if ((now - Volatile.Read(ref _lastLabelsTick)) / freq >= LabelIntervalSeconds)
        {
            Volatile.Write(ref _lastLabelsTick, now);
            flags |= FlagLabels;
        }
        if (snap.IsRunning)
        {
            double spectrumInterval = 1.0 / Math.Clamp(_session.Settings.UiFps, 10, 60);
            if ((now - Volatile.Read(ref _lastSpectrumTick)) / freq >= spectrumInterval)
            {
                Volatile.Write(ref _lastSpectrumTick, now);
                flags |= FlagSpectrum;
            }
        }
        else
        {
            // Engine stopped: let the next label refresh clear the spectrum once.
            flags &= ~FlagSpectrum;
        }
        if (flags == 0) return;

        Volatile.Write(ref _pendingSnapshot, snap);
        Interlocked.Or(ref _pendingFlags, flags);
        if (Interlocked.Exchange(ref _updateQueued, 1) == 1) return;
        OnUi(ApplyPendingSnapshot);
    }

    private void ApplyPendingSnapshot()
    {
        Interlocked.Exchange(ref _updateQueued, 0);
        int flags = Interlocked.Exchange(ref _pendingFlags, 0);
        var snap = Volatile.Read(ref _pendingSnapshot);
        if (flags == 0 || snap == null || !_isActive) return;
        if ((flags & FlagLabels) != 0) UpdateLabels(snap);
        if ((flags & FlagSpectrum) != 0) SpectrumBins = snap.IsRunning ? snap.BinsDb : SilentBins;
    }

    private void UpdateLabels(EngineSnapshot s)
    {
        bool running = s.IsRunning;
        EngineRunning = running;
        EngineError = !running && s.LastError != 0;

        var defaultOutput = _session.Devices.Snapshot.DefaultOutput?.Name.Trim() ?? "Belum tersedia.";
        var outputName = string.IsNullOrWhiteSpace(s.DeviceName) ? defaultOutput : s.DeviceName;
        OutputDeviceName = outputName;
        SampleRateLabel = running && s.SampleRate > 0 ? $"{s.SampleRate:N0} Hz" : "Belum tersedia.";
        BitDepthLabel = running && s.BitsPerSample > 0 ? $"{s.BitsPerSample}-bit{(s.IsFloat ? " float" : " PCM")}" : "Belum tersedia.";
        ChannelsLabel = running && s.Channels > 0 ? $"{s.Channels} channel" : "Belum tersedia.";
        FftSizeLabel = running && s.FftSize > 0 ? $"{s.FftSize} titik" : "Belum tersedia.";
        LatencyLabel = s.StreamLatencyAvailable ? $"{s.StreamLatencyMs:0.0} ms" : "Belum tersedia.";
        LatencySubtext = running
            ? $"Stream latency tidak diekspos WASAPI shared mode (0 ms). Device period: {s.DefaultPeriodMs:0.00} ms (min {s.MinPeriodMs:0.00} ms)."
            : "WASAPI shared mode tidak mengekspos latency aktual.";
        CpuLabel = running ? $"{s.CpuPercent:0.0}%" : "Belum tersedia.";
        CpuSubtext = "CPU proses Aurora (dinormalisasi jumlah core logis).";
        PeakLabel = running ? FormatDb(s.PeakDb) : "Belum tersedia.";
        RmsLabel = running ? FormatDb(s.RmsDb) : "Belum tersedia.";
        FramesLabel = running ? $"{s.FramesSeen:N0} frame" : "Belum tersedia.";
        DspFramesLabel = running ? $"{s.DspFramesProcessed:N0} frame" : "Belum tersedia.";
        ClippedLabel = running ? $"{s.ClippedSamples:N0} sample" : "Belum tersedia.";
        IsSignalActive = running && s.SignalActive;
        DefaultPeriodText = running ? $"{s.DefaultPeriodMs:0.00} ms" : "Belum tersedia.";
        EngineErrorText = EngineError
            ? $"Kode error 0x{s.LastError:X8}. Pastikan endpoint output aktif dan layanan Windows Audio berjalan."
            : string.Empty;

        if (!running) SpectrumBins = SilentBins;

        UpdateSessionLabels();
        UpdateStatusItems(s);
    }

    private void UpdateSessionLabels()
    {
        var apo = _session.ApoStatus.StatusLabel;
        if (_apoStatusLabel != apo) { _apoStatusLabel = apo; RaisePropertyChanged(nameof(ApoStatusLabel)); }

        var preset = _session.CurrentPreset;
        var presetName = preset?.Name ?? "Belum ada preset.";
        if (_activePresetName != presetName) { _activePresetName = presetName; RaisePropertyChanged(nameof(ActivePresetName)); }
        var presetDetail = preset == null
            ? "Belum ada preset."
            : $"{preset.DisplayCategory} • {(preset.IsCustom ? "Kustom" : "Bawaan")}{(_session.IsDirty ? " • diubah" : "")}";
        if (_activePresetDetail != presetDetail) { _activePresetDetail = presetDetail; RaisePropertyChanged(nameof(ActivePresetDetail)); }

        var devices = _session.Devices.Snapshot;
        var countText = devices.Devices.Count == 0
            ? "Belum tersedia."
            : $"{devices.Devices.Count(d => d.IsRender)} output • {devices.Devices.Count(d => !d.IsRender)} input";
        if (_deviceCountText != countText) { _deviceCountText = countText; RaisePropertyChanged(nameof(DeviceCountText)); }
    }

    private void UpdateStatusItems(EngineSnapshot s)
    {
        var devSnap = _session.Devices.Snapshot;
        var apo = _session.ApoStatus;

        var rows = new (string Name, string Status, string Detail)[]
        {
            ("Monitor Loopback",
             s.IsRunning ? DiagnosticStatus.Normal : (s.LastError != 0 ? DiagnosticStatus.Error : DiagnosticStatus.Warning),
             s.IsRunning ? $"{s.SampleRate:N0} Hz • {s.Channels} ch • {FormatDb(s.RmsDb)} RMS" : "Tidak berjalan."),
            ("DSP Processor",
             s.IsRunning ? (s.NonFiniteSamples > 0 || s.ClippedSamples > 0 ? DiagnosticStatus.Warning : DiagnosticStatus.Normal) : DiagnosticStatus.NotAvailable,
             s.IsRunning ? $"Peak {FormatDb(s.DspPeakDb)} • limiter {(s.LimiterEngaged ? "bekerja" : "siaga")} • {s.ClippedSamples:N0} clip" : "Belum tersedia."),
            ("Audio Endpoint",
             devSnap.Supported && devSnap.Devices.Count > 0 ? DiagnosticStatus.Normal : DiagnosticStatus.Error,
             _deviceCountText),
            ("System-Wide APO",
             apo.Active ? DiagnosticStatus.NotTested : DiagnosticStatus.NotAvailable,
             apo.Active ? "Terdaftar, belum diuji pada aliran nyata." : "Belum terpasang — hanya monitor loopback."),
            ("Shared Parameter Block",
             apo.SharedBlockOpen ? DiagnosticStatus.Normal : DiagnosticStatus.NotAvailable,
             apo.SharedBlockOpen ? "Parameter dipublikasikan (seqlock)." : "Belum dibuka.")
        };

        if (StatusItems.Count != rows.Length)
        {
            StatusItems.Clear();
            foreach (var row in rows)
            {
                var item = new DashboardStatusItem();
                item.Update(row.Name, row.Detail, row.Status);
                StatusItems.Add(item);
            }
            return;
        }
        for (int i = 0; i < rows.Length; i++)
        {
            StatusItems[i].Update(rows[i].Name, rows[i].Detail, rows[i].Status);
        }
    }

    private async Task StartAsync()
    {
        bool ok = await _session.Engine.StartAsync().ConfigureAwait(true);
        _session.Log.Info("Engine", ok ? "Monitor loopback dimulai dari Dashboard." : "Monitor loopback gagal dimulai dari Dashboard.");
        RefreshFromSession();
    }

    private async Task StopAsync()
    {
        await _session.Engine.StopAsync().ConfigureAwait(true);
        _session.Log.Info("Engine", "Monitor loopback dihentikan dari Dashboard.");
        RefreshFromSession();
    }

    private static string FormatDb(float db) => db <= -119f ? "-∞ dBFS" : $"{db:0.0} dBFS";
}
