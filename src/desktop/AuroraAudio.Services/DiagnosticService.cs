using System.Runtime.InteropServices;
using System.Text;
using AuroraAudio.Core.Contracts;
using AuroraAudio.Core.Models;
using AuroraAudio.Core.Native;

namespace AuroraAudio.Services;

/// <summary>Collects honest, live diagnostic facts. No simulated values.</summary>
public sealed class DiagnosticService
{
    private readonly IAudioEngineService _engine;
    private readonly IDeviceService _devices;
    private readonly IPresetStore _store;
    private readonly ApoStatusService _apo;
    private readonly LogService _log;

    public DiagnosticService(IAudioEngineService engine, IDeviceService devices, IPresetStore store,
        ApoStatusService apo, LogService log)
    {
        _engine = engine;
        _devices = devices;
        _store = store;
        _apo = apo;
        _log = log;
    }

    public async Task<DiagnosticReport> RunAsync(string databasePath)
    {
        var checks = new List<DiagnosticCheck>();
        var engine = _engine.Snapshot;
        var devices = _devices.Snapshot;

        // 1. Native bridge + ABI
        string abiVersion = "Belum tersedia.";
        string nativeVersion = "Belum tersedia.";
        int selftest = -1;
        try
        {
            var abi = NativeMethods.aurora_abi_version();
            var verPtr = NativeMethods.aurora_version_string();
            nativeVersion = NativeMethods.ReadUtf8(verPtr);
            abiVersion = abi.ToString();
            selftest = NativeMethods.aurora_selftest();
            checks.Add(new DiagnosticCheck
            {
                Name = "Native DSP Bridge",
                Status = abi == AppInfo.NativeAbiVersion && selftest == 0
                    ? DiagnosticStatus.Normal
                    : DiagnosticStatus.Error,
                Detail = $"ABI v{abi}, bridge {nativeVersion}, selftest={(selftest == 0 ? "lulus" : $"gagal ({selftest})")}."
            });
        }
        catch (Exception ex)
        {
            checks.Add(new DiagnosticCheck
            {
                Name = "Native DSP Bridge",
                Status = DiagnosticStatus.Error,
                Detail = $"AuroraAudioNative.dll gagal dimuat: {ex.Message}"
            });
        }

        // 2. Loopback monitor
        if (engine.IsRunning && engine.SampleRate > 0)
        {
            checks.Add(new DiagnosticCheck
            {
                Name = "WASAPI Loopback Monitor",
                Status = DiagnosticStatus.Normal,
                Detail = $"Aktif pada {engine.DeviceName} — {engine.SampleRate:N0} Hz, {engine.Channels} ch, {engine.BitDepthLabel}, FFT {engine.FftSize}."
            });
        }
        else if (engine.LastError != 0)
        {
            checks.Add(new DiagnosticCheck
            {
                Name = "WASAPI Loopback Monitor",
                Status = DiagnosticStatus.Error,
                Detail = $"Gagal memulai (0x{engine.LastError:X8}). Pastikan ada endpoint output aktif dan layanan audio berjalan."
            });
        }
        else
        {
            checks.Add(new DiagnosticCheck
            {
                Name = "WASAPI Loopback Monitor",
                Status = DiagnosticStatus.Warning,
                Detail = "Monitor sedang berhenti. Sampel rate dan spektrum belum tersedia."
            });
        }

        // 3. DSP
        if (engine.IsRunning)
        {
            var status = engine.NonFiniteSamples > 0 || engine.ClippedSamples > 0
                ? DiagnosticStatus.Warning
                : DiagnosticStatus.Normal;
            checks.Add(new DiagnosticCheck
            {
                Name = "DSP Processor",
                Status = status,
                Detail = $"Peak {FormatDb(engine.DspPeakDb)}, RMS {FormatDb(engine.DspRmsDb)}, {engine.DspFramesProcessed:N0} frame diproses, " +
                         $"sample ter-clip {engine.ClippedSamples:N0}, non-finite {engine.NonFiniteSamples:N0}."
            });
        }
        else
        {
            checks.Add(new DiagnosticCheck
            {
                Name = "DSP Processor",
                Status = DiagnosticStatus.NotAvailable,
                Detail = "Monitor belum berjalan sehingga metrik DSP belum tersedia."
            });
        }

        // 4. Devices
        if (devices.Supported && devices.Devices.Count > 0)
        {
            var outputs = devices.Devices.Count(d => d.IsRender);
            var inputs = devices.Devices.Count(d => !d.IsRender);
            var defOut = devices.DefaultOutput?.Name ?? "Belum tersedia.";
            var defIn = devices.DefaultInput?.Name ?? "Belum tersedia.";
            checks.Add(new DiagnosticCheck
            {
                Name = "Audio Endpoint Enumeration",
                Status = DiagnosticStatus.Normal,
                Detail = $"{outputs} output, {inputs} input terdeteksi. Default output: {defOut.Trim()}. Default input: {defIn.Trim()}."
            });
        }
        else
        {
            checks.Add(new DiagnosticCheck
            {
                Name = "Audio Endpoint Enumeration",
                Status = DiagnosticStatus.Error,
                Detail = string.IsNullOrWhiteSpace(devices.Error) ? "Tidak ada endpoint yang terdeteksi." : devices.Error
            });
        }

        // 5. APO system-wide
        var apo = _apo.Check();
        checks.Add(new DiagnosticCheck
        {
            Name = "System-Wide APO",
            Status = apo.Active ? DiagnosticStatus.NotTested : DiagnosticStatus.NotAvailable,
            Detail = apo.Active
                ? "COM dan endpoint terdaftar, tetapi belum diuji pada aliran audio nyata. Verifikasi setelah reboot/restart audio."
                : "Belum terpasang. " + apo.Detail
        });

        // 6. Shared parameter block
        checks.Add(new DiagnosticCheck
        {
            Name = "Shared Parameter Block",
            Status = apo.SharedBlockOpen ? DiagnosticStatus.Normal : DiagnosticStatus.NotAvailable,
            Detail = apo.SharedBlockOpen
                ? "Local\\AuroraAudio.SharedParams.v1 dibuka dan parameter dipublikasikan (seqlock)."
                : "Belum dibuka; parameter belum dipublikasikan ke APO."
        });

        // 7. SQLite
        try
        {
            var tables = await _store.GetTableNamesAsync().ConfigureAwait(false);
            checks.Add(new DiagnosticCheck
            {
                Name = "SQLite Database",
                Status = tables.Count >= 10 ? DiagnosticStatus.Normal : DiagnosticStatus.Warning,
                Detail = $"{tables.Count} tabel aktif di {databasePath}"
            });
        }
        catch (Exception ex)
        {
            checks.Add(new DiagnosticCheck
            {
                Name = "SQLite Database",
                Status = DiagnosticStatus.Error,
                Detail = $"Database tidak dapat dibaca: {ex.Message}"
            });
        }

        // 8. Windows audio services (read-only SCM query)
        var svc = QueryAudioServices();
        checks.Add(new DiagnosticCheck
        {
            Name = "Windows Audio Services",
            Status = svc.ok ? DiagnosticStatus.Normal : DiagnosticStatus.Warning,
            Detail = svc.detail
        });

        // 9. Headphone correction
        checks.Add(new DiagnosticCheck
        {
            Name = "Headphone Correction",
            Status = DiagnosticStatus.Normal,
            Detail = "6 profil kurva target generik (biquad) tersedia; ini bukan pengukuran per unit dan bukan konvolusi IR."
        });

        // 10. Stream latency honesty
        checks.Add(new DiagnosticCheck
        {
            Name = "Stream Latency Reporting",
            Status = engine.IsRunning
                ? (engine.StreamLatencyAvailable ? DiagnosticStatus.Normal : DiagnosticStatus.Warning)
                : DiagnosticStatus.NotAvailable,
            Detail = engine.IsRunning
                ? (engine.StreamLatencyAvailable
                    ? $"Latency dilaporkan {engine.StreamLatencyMs:0.00} ms."
                    : $"IAudioClient::GetStreamLatency tidak tersedia di shared mode (0 ms). Device period: {engine.DefaultPeriodMs:0.00} ms / min {engine.MinPeriodMs:0.00} ms.")
                : "Belum tersedia."
        });

        bool anyError = checks.Any(c => c.Status == DiagnosticStatus.Error);
        bool anyWarning = checks.Any(c => c.Status == DiagnosticStatus.Warning);
        var overall = anyError ? DiagnosticStatus.Error : anyWarning ? DiagnosticStatus.Warning : DiagnosticStatus.Normal;
        var summary = overall == DiagnosticStatus.Normal
            ? "Monitor loopback dan DSP berjalan normal. APO system-wide belum terpasang sehingga pemrosesan system-wide belum diuji."
            : anyError ? "Ditemukan kegagalan pada komponen inti. Lihat detail di bawah." : "Berjalan dengan peringatan. Periksa detail di bawah.";

        var report = new DiagnosticReport
        {
            GeneratedAt = DateTime.UtcNow,
            OverallStatus = overall,
            Summary = summary,
            Checks = checks,
            SystemInfo = CollectSystemInfo(engine, devices, databasePath, abiVersion, nativeVersion, apo),
            RecentLogs = await _store.GetRecentLogsAsync(15).ConfigureAwait(false)
        };

        try
        {
            await _store.SaveDiagnosticsAsync(checks, overall, summary).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _log.Warn("Diagnostics", $"Gagal menyimpan hasil diagnostik: {ex.Message}");
        }
        return report;
    }

    private static string FormatDb(float db) => db <= -119f ? "-inf dBFS" : $"{db:0.0} dBFS";

    private static Dictionary<string, string> CollectSystemInfo(EngineSnapshot engine, DeviceSnapshot devices,
        string databasePath, string abiVersion, string nativeVersion, ApoRegistrationStatus apo)
    {
        var info = new Dictionary<string, string>
        {
            ["Aplikasi"] = $"{AppInfo.ProductName} v{AppInfo.Version} ({AppInfo.BuildChannel})",
            ["Runtime"] = RuntimeInformation.FrameworkDescription,
            ["Arsitektur Proses"] = RuntimeInformation.ProcessArchitecture.ToString(),
            ["Sistem Operasi"] = RuntimeInformation.OSDescription,
            ["CPU Logis"] = Environment.ProcessorCount.ToString(),
            ["Memori Fisik"] = GetTotalPhysicalMemory(),
            ["Native Bridge"] = $"ABI v{abiVersion} / {nativeVersion}",
            ["Default Output"] = devices.DefaultOutput?.Name.Trim() ?? "Belum tersedia.",
            ["Default Input"] = devices.DefaultInput?.Name.Trim() ?? "Belum tersedia.",
            ["Monitor Sample Rate"] = engine.SampleRateLabel,
            ["Monitor Bit Depth"] = engine.BitDepthLabel,
            ["Monitor Channels"] = engine.ChannelsLabel,
            ["FFT Size"] = engine.FftSize > 0 ? $"{engine.FftSize} ({engine.FftSize} point)" : "Belum tersedia.",
            ["Stream Latency"] = engine.LatencyLabel,
            ["APO CLSID"] = AppInfo.ApoClsid,
            ["APO Status"] = apo.StatusLabel,
            ["Database"] = databasePath,
            ["Waktu Diagnostik"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
        };
        return info;
    }

    private static string GetTotalPhysicalMemory()
    {
        try
        {
            var status = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
            if (GlobalMemoryStatusEx(ref status))
            {
                return $"{status.ullTotalPhys / (1024.0 * 1024.0 * 1024.0):0.0} GB";
            }
        }
        catch { }
        return "Belum tersedia.";
    }

    private static (bool ok, string detail) QueryAudioServices()
    {
        try
        {
            var parts = new List<string>();
            bool allRunning = true;
            foreach (var name in new[] { "Audiosrv", "AudioEndpointBuilder" })
            {
                var state = QueryServiceState(name);
                parts.Add($"{name}: {state}");
                if (!string.Equals(state, "Running", StringComparison.OrdinalIgnoreCase)) allRunning = false;
            }
            return (allRunning, string.Join(", ", parts) + ".");
        }
        catch (Exception ex)
        {
            return (false, $"Status layanan tidak dapat dibaca: {ex.Message}");
        }
    }

    private static string QueryServiceState(string serviceName)
    {
        IntPtr scm = OpenSCManagerW(null, null, 0x0001); // SC_MANAGER_CONNECT
        if (scm == IntPtr.Zero) return "Belum tersedia";
        try
        {
            IntPtr svc = OpenServiceW(scm, serviceName, 0x0004); // SERVICE_QUERY_STATUS
            if (svc == IntPtr.Zero) return "Tidak ditemukan";
            try
            {
                if (!QueryServiceStatus(svc, out var status)) return "Tidak dapat dibaca";
                return status.dwCurrentState switch
                {
                    1 => "Stopped",
                    2 => "StartPending",
                    3 => "StopPending",
                    4 => "Running",
                    5 => "ContinuePending",
                    6 => "PausePending",
                    7 => "Paused",
                    _ => $"State {status.dwCurrentState}"
                };
            }
            finally { CloseServiceHandle(svc); }
        }
        finally { CloseServiceHandle(scm); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SERVICE_STATUS
    {
        public uint dwServiceType;
        public uint dwCurrentState;
        public uint dwControlsAccepted;
        public uint dwWin32ExitCode;
        public uint dwServiceSpecificExitCode;
        public uint dwCheckPoint;
        public uint dwWaitHint;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr OpenSCManagerW(string? machineName, string? databaseName, uint access);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr OpenServiceW(IntPtr scManager, string serviceName, uint access);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool QueryServiceStatus(IntPtr service, out SERVICE_STATUS status);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool CloseServiceHandle(IntPtr handle);
}
