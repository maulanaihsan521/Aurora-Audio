using AuroraAudio.Core.Contracts;
using AuroraAudio.Core.Models;
using Microsoft.Win32;

namespace AuroraAudio.Services;

/// <summary>Read-only inspection of APO registration. Never writes to the registry.</summary>
public sealed class ApoStatusService
{
    private readonly IDeviceService _devices;
    private readonly IAudioEngineService _engine;

    public ApoStatusService(IDeviceService devices, IAudioEngineService engine)
    {
        _devices = devices;
        _engine = engine;
    }

    public ApoRegistrationStatus Check()
    {
        bool comRegistered = false;
        bool endpointRegistered = false;
        var notes = new List<string>();
        try
        {
            using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var clsid = hklm.OpenSubKey($@"SOFTWARE\Classes\CLSID\{AppInfo.ApoClsid}\InprocServer32");
            comRegistered = clsid?.GetValue(null) is string dll && dll.Length > 0;
            if (comRegistered) notes.Add("COM InprocServer32 terdaftar.");
            else notes.Add("COM CLSID belum terdaftar.");

            var renders = _devices.Snapshot.Devices.Where(d => d.IsRender).ToList();
            const string fxValueName = "{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},15";
            foreach (var dev in renders)
            {
                if (string.IsNullOrWhiteSpace(dev.Id)) continue;
                try
                {
                    using var fx = hklm.OpenSubKey(
                        $@"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render\{dev.Id}\FxProperties");
                    if (fx?.GetValue(fxValueName) is string[] values &&
                        values.Any(v => string.Equals(v, AppInfo.ApoClsid, StringComparison.OrdinalIgnoreCase)))
                    {
                        endpointRegistered = true;
                        notes.Add($"Endpoint terdaftar: {dev.Name}");
                        break;
                    }
                }
                catch (Exception ex)
                {
                    notes.Add($"Tidak dapat membaca FxProperties ({ex.GetType().Name}).");
                    break;
                }
            }
            if (!endpointRegistered) notes.Add("Belum ada endpoint render dengan CompositeFX APO ini.");
        }
        catch (Exception ex)
        {
            notes.Add($"Registry tidak dapat dibaca: {ex.Message}");
        }

        bool shared = _engine is AudioEngineService svc && svc.SharedBlockOpen;
        if (shared) notes.Add("Shared parameter block terbuka; parameter dipublikasikan (seqlock).");
        else notes.Add("Shared parameter block belum dibuka oleh monitor.");
        notes.Add("Aktivasi APO dan verifikasi system-wide memerlukan izin admin, reboot/restart audio, dan pengujian pada endpoint nyata.");

        return new ApoRegistrationStatus
        {
            ComRegistered = comRegistered,
            EndpointRegistered = endpointRegistered,
            SharedBlockOpen = shared,
            Detail = string.Join(" ", notes)
        };
    }
}

/// <summary>
/// Optional per-user "start with Windows" registration (HKCU Run). Only invoked
/// after the user explicitly confirms the change in Settings.
/// </summary>
public sealed class StartupRegistrationService
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "AuroraAudioProfessional";

    public bool IsRegistered()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: false);
            return key?.GetValue(ValueName) is string s && s.Length > 0;
        }
        catch
        {
            return false;
        }
    }

    public void SetEnabled(bool enabled, string? processPath = null, string? baseDirectory = null)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
        if (enabled)
        {
            key.SetValue(ValueName, BuildStartupCommand(processPath ?? Environment.ProcessPath, baseDirectory ?? AppContext.BaseDirectory),
                RegistryValueKind.String);
        }
        else
        {
            key.DeleteValue(ValueName, throwOnMissingValue: false);
        }
    }

    /// <summary>
    /// Builds the HKCU Run command for the self-contained apphost or the local dotnet host
    /// (when launched as "dotnet AuroraAudio.dll", passing only --minimized to dotnet.exe would fail).
    /// </summary>
    public static string BuildStartupCommand(string? processPath, string baseDirectory)
    {
        if (string.IsNullOrWhiteSpace(baseDirectory)) baseDirectory = AppContext.BaseDirectory;
        if (string.IsNullOrWhiteSpace(processPath))
        {
            processPath = Path.Combine(baseDirectory, "AuroraAudio.exe");
        }

        string fileName = Path.GetFileName(processPath);
        if (fileName.Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase) ||
            fileName.Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            string dll = Path.Combine(baseDirectory, "AuroraAudio.dll");
            return File.Exists(dll)
                ? $"\"{processPath}\" \"{dll}\" --minimized"
                : $"\"{Path.Combine(baseDirectory, "AuroraAudio.exe")}\" --minimized";
        }

        return $"\"{processPath}\" --minimized";
    }
}
