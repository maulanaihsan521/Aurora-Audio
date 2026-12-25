using System.Runtime.InteropServices;
using AuroraAudio.Core.Contracts;
using AuroraAudio.Core.Native;
using AuroraAudio.Services;

namespace AuroraAudio.ViewModels;

public sealed class AboutViewModel : PageViewModelBase
{
    private readonly AudioSession _session;

    public AboutViewModel(AudioSession session)
    {
        _session = session;
        _session.ApoStatusChanged += (_, _) => OnUi(RaisePropertyChangedAll);
        RefreshFromSession();
    }

    public string ProductName => AppInfo.ProductName;
    public string VersionText => $"Versi {AppInfo.Version} • {AppInfo.BuildChannel}";
    public string Tagline => AppInfo.Tagline;
    public string Description =>
        "Aurora Audio Professional adalah aplikasi audio Windows native: monitor loopback WASAPI, mesin DSP C++20 real-time, " +
        "equalizer grafis 10/15/31 band, parametric EQ, koreksi headphone, efek dinamis, dan pustaka preset berbasis SQLite.";
    public string ArchitectureText => $"{RuntimeInformation.FrameworkDescription} • WPF / MVVM • C++20 native • {RuntimeInformation.ProcessArchitecture}";
    public string OsText => RuntimeInformation.OSDescription;
    public string NativeAbiText
    {
        get
        {
            try
            {
                var v = NativeMethods.aurora_abi_version();
                var s = NativeMethods.ReadUtf8(NativeMethods.aurora_version_string());
                return $"ABI v{v} • bridge {s} • selftest {(NativeMethods.aurora_selftest() == 0 ? "lulus" : "gagal")}";
            }
            catch (Exception ex)
            {
                return $"Belum tersedia ({ex.Message})";
            }
        }
    }
    public string ApoClsid => AppInfo.ApoClsid;
    public string ApoStatusLabel => _session.ApoStatus.StatusLabel;
    public string ApoStatusDetail => _session.ApoStatus.Detail;
    public string DatabasePath => _session.Store.DatabasePath;
    public string Copyright => $"© 2026 {AppInfo.Company}. Dibuat untuk Windows 10/11 x64.";
    public string LicenseNote => "Komponen pihak ketiga: .NET 8 (MIT), Microsoft.Data.Sqlite (MIT), SQLite (Public Domain), Inter (SIL OFL 1.1), xUnit (Apache 2.0).";

    public IReadOnlyList<string> Capabilities { get; } = new[]
    {
        "Deteksi endpoint Core Audio otomatis + notifikasi hotplug (IMMNotificationClient)",
        "Monitor loopback WASAPI shared mode dengan sample rate, bit depth, kanal, dan periode perangkat nyata",
        "FFT radix-2 + analyzer spektrum 64 bin log (20 Hz–20 kHz) dengan seqlock snapshot",
        "DSP C++20: EQ grafis 10/15/31 band, parametric hingga 16 filter, headphone hingga 16 filter",
        "Efek: bass boost, treble, compressor soft-knee, limiter, stereo width/balance/mono-bass, crossfeed, surround M/S, loudness RMS",
        "SQLite 10 tabel: preset, pengaturan, snapshot, perangkat, event, log, diagnostik, profil, sesi",
        "Diagnostik jujur + ekspor laporan, tema terang/gelap, 12 preset bawaan + preset kustom"
    };

    public IReadOnlyList<string> Limitations { get; } = new[]
    {
        "Pemrosesan system-wide memerlukan APO opsional yang didaftarkan dengan izin admin dan diuji pada endpoint nyata; status saat ini belum terverifikasi.",
        "Stream latency aktual tidak diekspos WASAPI shared mode (GetStreamLatency = 0); yang ditampilkan adalah device period.",
        "Profil headphone adalah kurva target generik berbasis biquad, bukan pengukuran per unit atau konvolusi impulse response.",
        "Loudness menggunakan target RMS dBFS, bukan LUFS; Surround adalah virtualizer stereo M/S, bukan multichannel."
    };

    public override void RefreshFromSession() => RaisePropertyChangedAll();

    private void RaisePropertyChangedAll()
    {
        foreach (var name in new[]
        {
            nameof(NativeAbiText), nameof(ApoStatusLabel), nameof(ApoStatusDetail), nameof(DatabasePath)
        }) RaisePropertyChanged(name);
    }
}
