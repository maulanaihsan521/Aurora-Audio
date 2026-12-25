using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using AuroraAudio.Core.Contracts;
using AuroraAudio.Core.Models;
using AuroraAudio.Core.Native;

namespace AuroraAudio.Services;

/// <summary>
/// Managed wrapper around the native WASAPI shared-mode loopback capture engine.
/// The loopback engine copies the default render stream into the DSP + analyzer for
/// real-time monitoring; it does NOT alter what the user hears. System-wide audio
/// processing requires the optional APO (see docs/APO_SETUP.md).
/// </summary>
public sealed class AudioEngineService : IAudioEngineService
{
    private readonly IntPtr _handle;
    private readonly object _lifecycleLock = new();
    private readonly object _paramsLock = new();
    private readonly object _pollLock = new();
    private readonly object _sampleLock = new();
    private readonly Action<string, string>? _log;
    private readonly Process _process = Process.GetCurrentProcess();
    private CancellationTokenSource? _pollCts;
    private Task? _pollTask;
    private DspState? _pendingParams;
    private int _pendingFft = 4096;
    private EngineSnapshot _snapshot = EngineSnapshot.Initial;
    private volatile bool _disposed;
    private bool _sharedOpen;

    // CPU meter (process CPU, normalized by logical processor count); sampled at 2 Hz.
    private TimeSpan _lastCpuTime;
    private long _lastCpuTimestamp;
    private double _cpuPercent;

    // Cached endpoint name to avoid decoding UTF-8 on every poll tick.
    private readonly byte[] _lastDeviceNameRaw = new byte[256];
    private string _cachedDeviceName = string.Empty;

    public AudioEngineService(Action<string, string>? log = null)
    {
        _log = log;
        _handle = NativeMethods.aurora_engine_create();
        if (_handle == IntPtr.Zero)
        {
            LastCreateError = "aurora_engine_create returned null (native bridge missing?)";
        }
    }

    public string? LastCreateError { get; }
    public bool IsRunning => !_disposed && _handle != IntPtr.Zero && NativeMethods.aurora_engine_is_running(_handle) != 0;
    public EngineSnapshot Snapshot => Volatile.Read(ref _snapshot);
    public bool SharedBlockOpen { get { lock (_paramsLock) return _sharedOpen; } }
    public bool ParamsPublished { get; private set; }

    public event EventHandler? SnapshotUpdated;

    public async Task<bool> StartAsync(CancellationToken cancellationToken = default)
    {
        if (_disposed || _handle == IntPtr.Zero) return false;
        if (IsRunning) return true;

        bool ok = await Task.Run(() =>
        {
            // Serialize with Dispose so the native handle cannot be destroyed mid-call.
            lock (_lifecycleLock)
            {
                if (_disposed || _handle == IntPtr.Zero) return false;
                try
                {
                    int hr = NativeMethods.aurora_engine_start(_handle);
                    if (hr != 0)
                    {
                        _log?.Invoke("ERROR", $"Engine start failed: 0x{hr:X8}");
                        UpdateSnapshotFromNative();
                        return false;
                    }
                    NativeMethods.aurora_engine_set_fft_size(_handle, _pendingFft);
                    lock (_paramsLock)
                    {
                        if (_pendingParams != null)
                        {
                            unsafe
                            {
                                var np = DspMapper.ToNative(_pendingParams);
                                NativeMethods.aurora_engine_set_params(_handle, &np);
                            }
                        }
                    }
                    _log?.Invoke("INFO", "WASAPI shared-mode loopback monitor started.");
                    UpdateSnapshotFromNative();
                    return true;
                }
                catch (Exception ex)
                {
                    _log?.Invoke("ERROR", $"Engine start exception: {ex.Message}");
                    return false;
                }
            }
        }, cancellationToken).ConfigureAwait(false);

        if (ok)
        {
            StartPolling();
            // The capture thread opens the endpoint asynchronously; wait briefly so the
            // snapshot (device name, sample rate, channels) is populated for callers.
            for (int i = 0; i < 60 && Snapshot.SampleRate <= 0 && IsRunning; i++)
            {
                await Task.Delay(25).ConfigureAwait(false);
                UpdateSnapshotFromNative();
            }
            UpdateSnapshotFromNative();
            // aurora_engine_start only launches the capture thread; initialization
            // errors (no endpoint, WASAPI failure) surface asynchronously in the snapshot.
            if (!IsRunning || Snapshot.LastError != 0 || Snapshot.SampleRate <= 0)
            {
                int err = Snapshot.LastError;
                _log?.Invoke("ERROR", err != 0
                    ? $"Loopback monitor failed to start: 0x{err:X8}"
                    : "Loopback monitor did not report an endpoint format in time.");
                StopPolling();
                try { NativeMethods.aurora_engine_stop(_handle); } catch { /* ignore */ }
                UpdateSnapshotFromNative();
                ok = false;
            }
        }
        return ok;
    }

    public async Task StopAsync()
    {
        if (_disposed) return;
        await Task.Run(() =>
        {
            StopPolling();
            if (_disposed || _handle == IntPtr.Zero) return;
            try
            {
                NativeMethods.aurora_engine_stop(_handle);
                _log?.Invoke("INFO", "Loopback monitor stopped.");
            }
            catch (Exception ex)
            {
                _log?.Invoke("WARN", $"Engine stop exception: {ex.Message}");
            }
        }).ConfigureAwait(false);
        UpdateSnapshotFromNative();
    }

    public unsafe void ApplyParams(DspState state)
    {
        if (_disposed || _handle == IntPtr.Zero) return;
        var snapshot = state.Clone();
        lock (_paramsLock)
        {
            _pendingParams = snapshot;
            if (_disposed) return;
            try
            {
                lock (_sampleLock)
                {
                    if (_disposed || _handle == IntPtr.Zero) return;
                    var np = DspMapper.ToNative(snapshot);
                    NativeMethods.aurora_engine_set_params(_handle, &np);
                    if (!_sharedOpen)
                    {
                        // Native convention: S_OK (0) means success for aurora_shared_open/publish.
                        int openHr = NativeMethods.aurora_shared_open();
                        _sharedOpen = openHr == 0;
                        if (!_sharedOpen)
                        {
                            _log?.Invoke("WARN", $"Shared parameter block open failed: 0x{openHr:X8}");
                        }
                    }
                    if (_sharedOpen)
                    {
                        int publishHr = NativeMethods.aurora_shared_publish(&np);
                        ParamsPublished = publishHr == 0;
                        if (!ParamsPublished)
                        {
                            _log?.Invoke("WARN", $"Shared parameter publish failed: 0x{publishHr:X8}");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _log?.Invoke("WARN", $"Failed to apply DSP parameters: {ex.Message}");
            }
        }
    }

    public void SetFftSize(int fftSize)
    {
        _pendingFft = Math.Clamp(fftSize, 1024, 8192);
        if (!_disposed && _handle != IntPtr.Zero && IsRunning)
        {
            NativeMethods.aurora_engine_set_fft_size(_handle, _pendingFft);
        }
    }

    public void ResetPeak()
    {
        if (!_disposed && _handle != IntPtr.Zero) NativeMethods.aurora_engine_reset_peak(_handle);
    }

    private void StartPolling()
    {
        lock (_pollLock)
        {
            StopPollingLocked();
            var cts = new CancellationTokenSource();
            _pollCts = cts;
            var ct = cts.Token;
            _pollTask = Task.Run(async () =>
            {
                using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(33));
                try
                {
                    while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
                    {
                        if (_disposed) break;
                        UpdateSnapshotFromNative();
                    }
                }
                catch (OperationCanceledException) { }
                catch (ObjectDisposedException) { }
                catch (Exception ex)
                {
                    _log?.Invoke("WARN", $"Engine polling stopped: {ex.Message}");
                }
            });
        }
    }

    private void StopPolling()
    {
        lock (_pollLock)
        {
            StopPollingLocked();
        }
    }

    private void StopPollingLocked()
    {
        var cts = _pollCts;
        _pollCts = null;
        _pollTask = null;
        if (cts == null) return;
        try { cts.Cancel(); } catch { /* ignore */ }
        try { cts.Dispose(); } catch { /* ignore */ }
    }

    private unsafe void UpdateSnapshotFromNative()
    {
        if (_disposed) return;
        lock (_sampleLock)
        {
            if (_disposed || _handle == IntPtr.Zero) return;
            try
            {
                var info = new AuroraEngineInfo();
                var analysis = new AuroraAnalysis();
                var metrics = new AuroraDspMetrics();
                NativeMethods.aurora_engine_get_info(_handle, &info);
                NativeMethods.aurora_engine_get_analysis(_handle, &analysis);
                NativeMethods.aurora_engine_get_metrics(_handle, &metrics);

                var bins = new float[DspConstants.AnalyzerBins];
                for (int i = 0; i < bins.Length; i++) bins[i] = analysis.BinsDb[i];

                var raw = MemoryMarshal.CreateReadOnlySpan(ref info.DeviceName[0], 256);
                var deviceName = _cachedDeviceName;
                if (info.DeviceName[0] == 0)
                {
                    deviceName = string.Empty;
                }
                else if (!raw.SequenceEqual(_lastDeviceNameRaw))
                {
                    raw.CopyTo(_lastDeviceNameRaw);
                    int len = raw.IndexOf((byte)0);
                    if (len < 0) len = raw.Length;
                    deviceName = Encoding.UTF8.GetString(raw[..len]);
                }
                _cachedDeviceName = deviceName;

                UpdateCpu();

                var next = new EngineSnapshot
                {
                    IsRunning = info.Running != 0,
                    LastError = info.LastError,
                    SampleRate = info.SampleRate,
                    Channels = info.Channels,
                    BitsPerSample = info.BitsPerSample,
                    IsFloat = info.IsFloat != 0,
                    FftSize = info.FftSize,
                    StreamLatencyMs = info.StreamLatencyMs,
                    DefaultPeriodMs = info.DefaultPeriodMs,
                    MinPeriodMs = info.MinPeriodMs,
                    FramesProcessed = info.FramesProcessed,
                    DeviceName = deviceName,
                    CpuPercent = _cpuPercent,
                    AnalysisSequence = analysis.Sequence,
                    SignalActive = analysis.SignalActive != 0,
                    BinsDb = bins,
                    PeakDb = analysis.PeakDb,
                    RmsDb = analysis.RmsDb,
                    FramesSeen = analysis.FramesSeen,
                    DspPeakDb = metrics.PeakDb,
                    DspRmsDb = metrics.RmsDb,
                    LimiterEngaged = metrics.LimiterEngaged != 0,
                    DspFramesProcessed = metrics.FramesProcessed,
                    ClippedSamples = metrics.ClippedSamples,
                    NonFiniteSamples = metrics.NonFiniteSamples
                };
                Volatile.Write(ref _snapshot, next);
                SnapshotUpdated?.Invoke(this, EventArgs.Empty);
            }
            catch (Exception ex)
            {
                _log?.Invoke("WARN", $"Snapshot read failed: {ex.Message}");
            }
        }
    }

    private void UpdateCpu()
    {
        var now = Stopwatch.GetTimestamp();
        var cpu = _process.TotalProcessorTime;
        if (_lastCpuTimestamp != 0)
        {
            // 0.5 s window keeps the meter stable without sampling a process handle 30x/s.
            double wallMs = (now - _lastCpuTimestamp) * 1000.0 / Stopwatch.Frequency;
            if (wallMs >= 500.0)
            {
                double cpuMs = (cpu - _lastCpuTime).TotalMilliseconds;
                double raw = cpuMs / (wallMs * Math.Max(1, Environment.ProcessorCount)) * 100.0;
                _cpuPercent = Math.Clamp(raw, 0.0, 100.0);
                _lastCpuTime = cpu;
                _lastCpuTimestamp = now;
            }
        }
        else
        {
            _lastCpuTime = cpu;
            _lastCpuTimestamp = now;
        }
    }

    public void Dispose()
    {
        IntPtr handle;
        lock (_lifecycleLock)
        {
            if (_disposed) return;
            _disposed = true;
            handle = _handle;
            StopPolling();
            try
            {
                lock (_sampleLock)
                {
                    if (handle != IntPtr.Zero)
                    {
                        NativeMethods.aurora_engine_stop(handle);
                        NativeMethods.aurora_engine_destroy(handle);
                    }
                }
                if (_sharedOpen)
                {
                    NativeMethods.aurora_shared_close();
                    _sharedOpen = false;
                }
                ParamsPublished = false;
            }
            catch { /* native teardown must never crash shutdown */ }
        }
        try { _process.Dispose(); } catch { /* ignore */ }
    }
}
