using System.Reflection;
using System.Runtime.InteropServices;

namespace AuroraAudio.Core.Native;

/// <summary>
/// P/Invoke surface for AuroraAudioNative.dll (stable C ABI v1).
/// The library is resolved from native\win-x64 next to the application first.
/// </summary>
public static unsafe class NativeMethods
{
    public const string LibraryName = "AuroraAudioNative";
    private static bool _resolverRegistered;

    static NativeMethods()
    {
        EnsureResolver();
    }

    public static void EnsureResolver()
    {
        if (_resolverRegistered) return;
        _resolverRegistered = true;
        NativeLibrary.SetDllImportResolver(typeof(NativeMethods).Assembly, Resolve);
    }

    private static IntPtr Resolve(string libraryName, Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (!string.Equals(libraryName, LibraryName, StringComparison.Ordinal) &&
            !string.Equals(libraryName, LibraryName + ".dll", StringComparison.OrdinalIgnoreCase))
        {
            return IntPtr.Zero;
        }

        var baseDir = AppContext.BaseDirectory;
        var candidates = new[]
        {
            Path.Combine(baseDir, "native", "win-x64", "AuroraAudioNative.dll"),
            Path.Combine(baseDir, "native", "AuroraAudioNative.dll"),
            Path.Combine(baseDir, "AuroraAudioNative.dll")
        };

        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate) && NativeLibrary.TryLoad(candidate, out var handle))
            {
                return handle;
            }
        }
        return IntPtr.Zero;
    }

    // ---------------- Library ----------------
    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern uint aurora_abi_version();

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr aurora_version_string();

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int aurora_selftest();

    // ---------------- DSP ----------------
    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void aurora_dsp_default_params(AuroraDspParams* outParams);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr aurora_dsp_create(int sampleRate, int channels);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void aurora_dsp_destroy(IntPtr handle);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int aurora_dsp_set_params(IntPtr handle, AuroraDspParams* parameters);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void aurora_dsp_process(IntPtr handle, float* interleaved, int frames);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int aurora_dsp_get_metrics(IntPtr handle, AuroraDspMetrics* metrics);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int aurora_dsp_response_db(AuroraDspParams* parameters, int sampleRate, double frequencyHz, double* outDb);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int aurora_dsp_graphic_frequencies(int bandCount, double* outFreqs, int maxCount);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int aurora_dsp_band_q(int bandCount);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int aurora_dsp_params_size();

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int aurora_dsp_filter_size();

    // ---------------- Engine ----------------
    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr aurora_engine_create();

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void aurora_engine_destroy(IntPtr handle);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int aurora_engine_start(IntPtr handle);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void aurora_engine_stop(IntPtr handle);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int aurora_engine_is_running(IntPtr handle);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int aurora_engine_set_params(IntPtr handle, AuroraDspParams* parameters);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int aurora_engine_set_fft_size(IntPtr handle, int fftSize);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int aurora_engine_get_info(IntPtr handle, AuroraEngineInfo* info);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int aurora_engine_get_analysis(IntPtr handle, AuroraAnalysis* analysis);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int aurora_engine_get_metrics(IntPtr handle, AuroraDspMetrics* metrics);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void aurora_engine_reset_peak(IntPtr handle);

    // ---------------- Devices ----------------
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate void AuroraDeviceEventCallback(int eventType, int flow, IntPtr deviceIdUtf8, IntPtr userData);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr aurora_devices_create();

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void aurora_devices_destroy(IntPtr handle);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int aurora_devices_set_callback(IntPtr handle, AuroraDeviceEventCallback callback, IntPtr userData);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int aurora_devices_get_json(IntPtr handle, byte* buffer, int bufferSize);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int aurora_devices_refresh(IntPtr handle);

    // ---------------- Shared APO parameter block ----------------
    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int aurora_shared_open();

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void aurora_shared_close();

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int aurora_shared_publish(AuroraDspParams* parameters);

    // ---------------- Helpers ----------------
    public static string ReadUtf8(IntPtr ptr)
    {
        return ptr == IntPtr.Zero ? string.Empty : Marshal.PtrToStringUTF8(ptr) ?? string.Empty;
    }
}
