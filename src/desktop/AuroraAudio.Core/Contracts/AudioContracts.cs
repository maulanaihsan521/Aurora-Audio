using AuroraAudio.Core.Models;

namespace AuroraAudio.Core.Contracts;

/// <summary>Immutable snapshot of the native loopback monitor / DSP engine state.</summary>
public sealed class EngineSnapshot
{
    public bool IsRunning { get; init; }
    public int LastError { get; init; }
    public int SampleRate { get; init; }
    public int Channels { get; init; }
    public int BitsPerSample { get; init; }
    public bool IsFloat { get; init; }
    public int FftSize { get; init; } = 4096;
    public double StreamLatencyMs { get; init; }
    public double DefaultPeriodMs { get; init; }
    public double MinPeriodMs { get; init; }
    public ulong FramesProcessed { get; init; }
    public string DeviceName { get; init; } = string.Empty;
    public double CpuPercent { get; init; }

    // Analysis (loopback monitor)
    public uint AnalysisSequence { get; init; }
    public bool SignalActive { get; init; }
    public float[] BinsDb { get; init; } = new float[DspConstants.AnalyzerBins];
    public float PeakDb { get; init; } = -120f;
    public float RmsDb { get; init; } = -120f;
    public ulong FramesSeen { get; init; }

    // DSP metrics
    public float DspPeakDb { get; init; }
    public float DspRmsDb { get; init; }
    public bool LimiterEngaged { get; init; }
    public ulong DspFramesProcessed { get; init; }
    public ulong ClippedSamples { get; init; }
    public ulong NonFiniteSamples { get; init; }

    public bool HasSampleFormat => SampleRate > 0 && Channels > 0;
    public bool StreamLatencyAvailable => IsRunning && StreamLatencyMs > 0.0005;
    public string SampleRateLabel => HasSampleFormat ? $"{SampleRate:N0} Hz" : "Belum tersedia.";
    public string BitDepthLabel => BitsPerSample > 0 ? $"{BitsPerSample}-bit{(IsFloat ? " float" : " PCM")}" : "Belum tersedia.";
    public string LatencyLabel => StreamLatencyAvailable ? $"{StreamLatencyMs:0.0} ms" : "Belum tersedia.";
    public string ChannelsLabel => Channels > 0 ? $"{Channels} ch" : "Belum tersedia.";

    public static EngineSnapshot Initial { get; } = new();
}

public sealed class ApoRegistrationStatus
{
    public bool ComRegistered { get; init; }
    public bool EndpointRegistered { get; init; }
    public bool SharedBlockOpen { get; init; }
    public bool Active => ComRegistered && EndpointRegistered;
    public string StatusLabel => Active ? "Registered (not verified)" : "Not Available";
    public string Detail { get; init; } = string.Empty;
}

public interface IAudioEngineService : IDisposable
{
    bool IsRunning { get; }
    EngineSnapshot Snapshot { get; }
    event EventHandler? SnapshotUpdated;

    Task<bool> StartAsync(CancellationToken cancellationToken = default);
    Task StopAsync();
    void ApplyParams(DspState state);
    void SetFftSize(int fftSize);
    void ResetPeak();
}

public interface IDeviceService : IDisposable
{
    DeviceSnapshot Snapshot { get; }
    event EventHandler? DevicesChanged;
    event EventHandler<string>? RawDeviceEvent;
    Task<DeviceSnapshot> RefreshAsync();
}

public interface IPresetStore
{
    string DatabasePath { get; }
    Task InitializeAsync();
    Task<List<Preset>> GetAllAsync();
    Task<Preset?> GetAsync(string id);
    Task UpsertAsync(Preset preset);
    Task DeleteAsync(string id);
    Task<AppSettings> GetSettingsAsync();
    Task SaveSettingsAsync(AppSettings settings);
    Task AddLogAsync(LogEntry entry);
    Task<List<LogEntry>> GetRecentLogsAsync(int limit = 80);
    Task AddDeviceEventAsync(DeviceEventRecord record);
    Task<List<DeviceEventRecord>> GetRecentDeviceEventsAsync(int limit = 40);
    Task SaveDiagnosticsAsync(IEnumerable<DiagnosticCheck> checks, string overall, string summary);
    Task<List<DiagnosticCheck>> GetLastDiagnosticsAsync();
    Task SaveSnapshotAsync(DspState state, string label);
    Task<string?> GetLastSnapshotJsonAsync();
    Task RecordSessionAsync(string deviceName, int sampleRate, int channels, string? error);
    Task<List<string>> GetTableNamesAsync();
}

public static class AppInfo
{
    public const string ProductName = "AURORA AUDIO PROFESSIONAL";
    public const string ShortName = "Aurora Audio";
    public const string Version = "1.0.0";
    public const string BuildChannel = "Stable";
    public const string Tagline = "Better Sound, Better Experience";
    public const string Company = "Aurora Audio";
    public const string ApoClsid = "{7C2E9C4B-6A1F-4E77-9B1E-5B6D1A9F0A01}";
    public const int NativeAbiVersion = 1;
}
