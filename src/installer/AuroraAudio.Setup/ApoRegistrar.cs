using System.Text.Json;
using AuroraAudio.Core.Contracts;
using Microsoft.Win32;

namespace AuroraAudio.Setup;

/// <summary>
/// Optional, explicitly confirmed APO registration. This modifies HKLM, requires
/// Administrator rights, and is NOT verified on a real audio endpoint from the
/// build environment. Every change is preceded by a JSON backup; failures roll back.
/// The installer never calls this unless the user passes --with-apo (and confirms).
/// </summary>
internal static class ApoRegistrar
{
    public const string FxValueName = "{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},15";
    private const string MmRenderPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render";
    private static readonly string ComClsidPath = $@"SOFTWARE\Classes\CLSID\{AppInfo.ApoClsid}";
    private static readonly string ComInprocPath = $@"SOFTWARE\Classes\CLSID\{AppInfo.ApoClsid}\InprocServer32";

    private sealed class EndpointBackup
    {
        public string EndpointId { get; set; } = string.Empty;
        public bool FxKeyExisted { get; set; }
        public string[]? ExistingValue { get; set; }
    }

    private sealed class ApoBackup
    {
        public string CreatedAt { get; set; } = string.Empty;
        public string Operation { get; set; } = string.Empty;
        public string Clsid { get; set; } = string.Empty;
        public bool ComKeyExisted { get; set; }
        public string? ComDefault { get; set; }
        public string? ComThreadingModel { get; set; }
        public List<EndpointBackup> Endpoints { get; set; } = new();
    }

    private static string BackupDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "AuroraAudio", "apo-backups");

    private static string[] ToMultiSz(object? value) => value switch
    {
        string[] arr => arr.Where(s => !string.IsNullOrEmpty(s)).ToArray(),
        string s when !string.IsNullOrEmpty(s) => new[] { s },
        _ => Array.Empty<string>()
    };

    private static RegistryKey OpenHklm() => RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);

    private static ApoBackup CaptureBackup(string operation, bool includeAllActive)
    {
        var backup = new ApoBackup
        {
            CreatedAt = DateTime.Now.ToString("O"),
            Operation = operation,
            Clsid = AppInfo.ApoClsid
        };
        using var hklm = OpenHklm();
        using (var com = hklm.OpenSubKey(ComClsidPath))
        {
            backup.ComKeyExisted = com != null;
        }
        using (var inproc = hklm.OpenSubKey(ComInprocPath))
        {
            backup.ComDefault = inproc?.GetValue(null) as string;
            backup.ComThreadingModel = inproc?.GetValue("ThreadingModel") as string;
        }
        using (var render = hklm.OpenSubKey(MmRenderPath))
        {
            if (render != null)
            {
                foreach (var id in render.GetSubKeyNames())
                {
                    using var ep = render.OpenSubKey(id);
                    if (ep == null) continue;
                    bool active = Convert.ToInt32(ep.GetValue("DeviceState", 0)) == 1;
                    using var fx = ep.OpenSubKey("FxProperties");
                    string[] existing = ToMultiSz(fx?.GetValue(FxValueName));
                    bool containsUs = existing.Any(v => string.Equals(v, AppInfo.ApoClsid, StringComparison.OrdinalIgnoreCase));
                    if (!includeAllActive && !containsUs) continue;
                    if (includeAllActive && !active && !containsUs) continue;
                    backup.Endpoints.Add(new EndpointBackup
                    {
                        EndpointId = id,
                        FxKeyExisted = fx != null,
                        ExistingValue = existing.Length == 0 ? null : existing
                    });
                }
            }
        }
        return backup;
    }

    private static string WriteBackup(ApoBackup backup)
    {
        Directory.CreateDirectory(BackupDirectory);
        string file = Path.Combine(BackupDirectory, $"apo-{backup.Operation.ToLowerInvariant()}-{DateTime.Now:yyyyMMdd-HHmmss}.json");
        File.WriteAllText(file, JsonSerializer.Serialize(backup, new JsonSerializerOptions { WriteIndented = true }));
        return file;
    }

    private static void RestoreBackup(ApoBackup backup)
    {
        using var hklm = OpenHklm();
        if (backup.ComKeyExisted)
        {
            using var inproc = hklm.CreateSubKey(ComInprocPath, writable: true);
            if (backup.ComDefault != null) inproc.SetValue(null, backup.ComDefault, RegistryValueKind.String);
            else inproc.DeleteValue(string.Empty, throwOnMissingValue: false);
            if (backup.ComThreadingModel != null) inproc.SetValue("ThreadingModel", backup.ComThreadingModel, RegistryValueKind.String);
            else inproc.DeleteValue("ThreadingModel", throwOnMissingValue: false);
        }
        else
        {
            hklm.DeleteSubKeyTree(ComClsidPath, throwOnMissingSubKey: false);
        }

        using var render = hklm.OpenSubKey(MmRenderPath, writable: true);
        if (render == null) return;
        foreach (var ep in backup.Endpoints)
        {
            using var epKey = render.OpenSubKey(ep.EndpointId, writable: true);
            if (epKey == null) continue;
            using var fx = epKey.OpenSubKey("FxProperties", writable: true);
            string[] current = ToMultiSz(fx?.GetValue(FxValueName));
            string[] restored = (ep.ExistingValue ?? Array.Empty<string>())
                .Concat(current.Where(v => !string.Equals(v, AppInfo.ApoClsid, StringComparison.OrdinalIgnoreCase)))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            if (restored.Length == 0)
            {
                fx?.DeleteValue(FxValueName, throwOnMissingValue: false);
            }
            else
            {
                var targetFx = fx ?? epKey.CreateSubKey("FxProperties", writable: true);
                targetFx.SetValue(FxValueName, restored, RegistryValueKind.MultiString);
            }
        }
    }

    public static void TryRegister(SetupOptions o, string installDir)
    {
        Console.WriteLine();
        Console.WriteLine("[APO] Permintaan pendaftaran APO system-wide (opsional, belum terverifikasi).");
        if (o.Sandbox)
        {
            Console.WriteLine("[APO] Dilewati dalam mode sandbox.");
            return;
        }
        if (!InstallerEngine.IsElevated())
        {
            Console.WriteLine("[APO] DILEWATI: pendaftaran APO membutuhkan hak Administrator (jalankan setup sebagai Administrator).");
            return;
        }
        if (!o.ConfirmApo)
        {
            if (o.Silent)
            {
                Console.WriteLine("[APO] DILEWATI: mode --silent membutuhkan --confirm-apo untuk mendaftarkan APO.");
                return;
            }
            Console.WriteLine("[APO] Langkah ini mengubah registry HKLM (COM CLSID + FxProperties endpoint render),");
            Console.WriteLine("[APO] memerlukan restart layanan audio/reboot, dan BELUM diuji pada endpoint nyata.");
            Console.WriteLine("[APO] Backup JSON akan dibuat sebelum perubahan; kegagalan akan di-rollback.");
            Console.Write("[APO] Ketik 'YA' untuk mendaftarkan APO sekarang: ");
            if (!string.Equals(Console.ReadLine()?.Trim(), "YA", StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine("[APO] Tidak dikonfirmasi; APO tidak didaftarkan.");
                return;
            }
        }

        string dll = Path.Combine(installDir, "native", "win-x64", "AuroraAudioAPO.dll");
        if (!File.Exists(dll))
        {
            Console.WriteLine($"[APO] DILEWATI: {dll} tidak ditemukan.");
            return;
        }

        ApoBackup? backup = null;
        try
        {
            backup = CaptureBackup("register", includeAllActive: true);
            string backupFile = WriteBackup(backup);
            Console.WriteLine($"[APO] Backup dibuat: {backupFile}");

            using var hklm = OpenHklm();
            using (var inproc = hklm.CreateSubKey(ComInprocPath, writable: true))
            {
                inproc.SetValue(null, dll, RegistryValueKind.String);
                inproc.SetValue("ThreadingModel", "Both", RegistryValueKind.String);
            }

            int modified = 0;
            using (var render = hklm.OpenSubKey(MmRenderPath, writable: true))
            {
                if (render != null)
                {
                    foreach (var epBackup in backup.Endpoints)
                    {
                        using var ep = render.OpenSubKey(epBackup.EndpointId, writable: true);
                        if (ep == null) continue;
                        using var fx = ep.CreateSubKey("FxProperties", writable: true);
                        string[] existing = ToMultiSz(fx.GetValue(FxValueName));
                        if (existing.Any(v => string.Equals(v, AppInfo.ApoClsid, StringComparison.OrdinalIgnoreCase))) continue;
                        fx.SetValue(FxValueName, existing.Append(AppInfo.ApoClsid).ToArray(), RegistryValueKind.MultiString);
                        modified++;
                    }
                }
            }
            Console.WriteLine($"[APO] Terdaftar: COM CLSID {AppInfo.ApoClsid} -> {dll}");
            Console.WriteLine($"[APO] {modified} endpoint render aktif diperbarui (FxProperties {FxValueName}).");
            Console.WriteLine("[APO] Status: Registered (not verified). Restart layanan audio/reboot lalu uji pada endpoint nyata.");
            Console.WriteLine("[APO] Rollback manual: pulihkan dari file backup JSON di atas atau jalankan uninstaller dengan --remove-apo.");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[APO] GAGAL: {ex.Message}");
            if (backup != null)
            {
                try
                {
                    RestoreBackup(backup);
                    Console.WriteLine("[APO] Perubahan yang sempat dibuat telah di-rollback dari backup.");
                }
                catch (Exception rex)
                {
                    Console.WriteLine($"[APO] ROLLBACK GAGAL: {rex.Message}. Pulihkan manual dari {BackupDirectory}.");
                }
            }
        }
    }

    public static void TryUnregisterIfOwned(SetupOptions o, string installDir)
    {
        if (o.Sandbox) return;
        string expectedDll = Path.Combine(installDir, "native", "win-x64", "AuroraAudioAPO.dll");
        using var hklm = OpenHklm();
        using var inproc = hklm.OpenSubKey(ComInprocPath);
        string? comDefault = inproc?.GetValue(null) as string;
        if (string.IsNullOrWhiteSpace(comDefault) ||
            !string.Equals(Path.GetFullPath(comDefault).TrimEnd('\\'), Path.GetFullPath(expectedDll).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
        {
            return; // no APO registration owned by this install folder
        }

        Console.WriteLine("[APO] Pendaftaran APO milik instalasi ini ditemukan.");
        if (!InstallerEngine.IsElevated())
        {
            Console.WriteLine("[APO] DILEWATI: menghapus pendaftaran APO butuh Administrator (jalankan uninstaller sebagai Administrator dengan --remove-apo).");
            return;
        }
        if (!o.RemoveApo)
        {
            if (o.Silent)
            {
                Console.WriteLine("[APO] DILEWATI: mode --silent butuh --remove-apo untuk menghapus pendaftaran APO.");
                return;
            }
            Console.Write("[APO] Ketik 'YA' untuk menghapus pendaftaran APO sekarang: ");
            if (!string.Equals(Console.ReadLine()?.Trim(), "YA", StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine("[APO] Pendaftaran APO dipertahankan.");
                return;
            }
        }

        try
        {
            var backup = CaptureBackup("unregister", includeAllActive: false);
            string backupFile = WriteBackup(backup);
            Console.WriteLine($"[APO] Backup dibuat: {backupFile}");

            using (var render = hklm.OpenSubKey(MmRenderPath, writable: true))
            {
                if (render != null)
                {
                    foreach (var id in render.GetSubKeyNames())
                    {
                        using var ep = render.OpenSubKey(id, writable: true);
                        using var fx = ep?.OpenSubKey("FxProperties", writable: true);
                        if (fx == null) continue;
                        string[] existing = ToMultiSz(fx.GetValue(FxValueName));
                        if (!existing.Any(v => string.Equals(v, AppInfo.ApoClsid, StringComparison.OrdinalIgnoreCase))) continue;
                        string[] remaining = existing.Where(v => !string.Equals(v, AppInfo.ApoClsid, StringComparison.OrdinalIgnoreCase)).ToArray();
                        if (remaining.Length == 0) fx.DeleteValue(FxValueName, throwOnMissingValue: false);
                        else fx.SetValue(FxValueName, remaining, RegistryValueKind.MultiString);
                    }
                }
            }
            hklm.DeleteSubKeyTree(ComClsidPath, throwOnMissingSubKey: false);
            Console.WriteLine("[APO] COM CLSID dan entri FxProperties milik Aurora Audio telah dihapus (restart audio diperlukan).");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[APO] Gagal menghapus pendaftaran APO: {ex.Message}");
        }
    }
}
