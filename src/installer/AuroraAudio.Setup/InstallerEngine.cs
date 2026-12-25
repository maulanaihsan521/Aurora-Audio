using System.Diagnostics;
using System.IO.Compression;
using System.Security.Principal;
using AuroraAudio.Core.Contracts;
using Microsoft.Win32;

namespace AuroraAudio.Setup;

internal static class InstallerEngine
{
    public const string AppName = "AURORA AUDIO PROFESSIONAL";
    public const string Publisher = "Aurora Audio";
    public const string Version = AppInfo.Version;
    public const string AppExeName = "AuroraAudio.exe";
    public const string SetupExeName = "AuroraAudio.Setup.exe";
    public const string EmbeddedPayloadResource = "AuroraAudio.Payload.zip";
    public const string UninstallKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\AuroraAudioProfessional";
    public const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string RunValueName = "AuroraAudioProfessional";

    public static string DefaultInstallDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "AuroraAudio");

    public static string UserDataDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AuroraAudio");

    public static string StartMenuFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Aurora Audio");

    public static string StartMenuShortcut => Path.Combine(StartMenuFolder, "Aurora Audio Professional.lnk");
    public static string StartMenuUninstallShortcut => Path.Combine(StartMenuFolder, "Uninstall Aurora Audio.lnk");

    public static string DesktopShortcut =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Aurora Audio Professional.lnk");

    public static bool IsElevated()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    private static bool Confirm(string question, bool defaultYes)
    {
        Console.Write($"{question} [{(defaultYes ? "Y/n" : "y/N")}]: ");
        string? answer = Console.ReadLine()?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(answer)) return defaultYes;
        return answer is "y" or "ya" or "yes";
    }

    private static bool HasEmbeddedPayload()
    {
        using var stream = typeof(InstallerEngine).Assembly.GetManifestResourceStream(EmbeddedPayloadResource);
        return stream != null;
    }

    /// <summary>Extracts the embedded single-file payload archive into a unique temp folder. Caller must delete it.</summary>
    private static string ExtractEmbeddedPayload()
    {
        using var stream = typeof(InstallerEngine).Assembly.GetManifestResourceStream(EmbeddedPayloadResource)
            ?? throw new InvalidOperationException("Sumber daya payload tertanam tidak ditemukan di installer.");
        string dir = Path.Combine(Path.GetTempPath(), "AuroraAudioSetup", "payload-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            ZipFile.ExtractToDirectory(stream, dir, overwriteFiles: true);
            return dir;
        }
        catch
        {
            TryDeleteExtractedPayload(dir);
            throw;
        }
    }

    /// <summary>Menghapus folder payload terekstrak dan folder induk sementara bila sudah kosong.</summary>
    private static void TryDeleteExtractedPayload(string dir)
    {
        TryDeleteDirectory(dir);
        try
        {
            string? parent = Path.GetDirectoryName(dir);
            if (!string.IsNullOrEmpty(parent) &&
                string.Equals(Path.GetFileName(parent), "AuroraAudioSetup", StringComparison.OrdinalIgnoreCase) &&
                Directory.Exists(parent) &&
                Directory.GetFileSystemEntries(parent).Length == 0)
            {
                Directory.Delete(parent);
            }
        }
        catch
        {
            // Folder induk mungkin sedang dipakai proses installer lain; abaikan.
        }
    }

    private static void TryDeleteDirectory(string dir)
    {
        for (int attempt = 0; attempt < 4; attempt++)
        {
            try
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
                return;
            }
            catch
            {
                Thread.Sleep(150);
            }
        }
    }

    private static bool ValidatePayload(string source, out List<string> missing)
    {
        missing = new List<string>();
        string[] required =
        {
            AppExeName,
            "AuroraAudio.dll",
            Path.Combine("native", "win-x64", "AuroraAudioNative.dll"),
            Path.Combine("native", "win-x64", "AuroraAudioAPO.dll")
        };
        foreach (var rel in required)
        {
            if (!File.Exists(Path.Combine(source, rel))) missing.Add(rel);
        }
        return missing.Count == 0;
    }

    private static string NormalizeDir(string dir) => Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    // ------------------------------------------------------------------
    // Install
    // ------------------------------------------------------------------
    public static int Install(SetupOptions o)
    {
        string? embeddedTemp = null;
        try
        {
            return InstallCore(o, out embeddedTemp);
        }
        finally
        {
            if (embeddedTemp != null) TryDeleteExtractedPayload(embeddedTemp);
        }
    }

    private static int InstallCore(SetupOptions o, out string? embeddedTemp)
    {
        embeddedTemp = null;
        Console.WriteLine($"{AppName} {Version} - Installer");
        Console.WriteLine($"Mode       : {(o.Silent ? "silent" : "interaktif")}{(o.DryRun ? " (dry-run)" : string.Empty)}{(o.Sandbox ? " [sandbox]" : string.Empty)}");
        Console.WriteLine($"Builder    : {(IsElevated() ? "Administrator" : "per-user (tanpa admin)")}");

        string source;
        bool embeddedSource = false;
        if (o.SourceDir != null)
        {
            source = NormalizeDir(o.SourceDir);
        }
        else
        {
            string beside = Path.Combine(AppContext.BaseDirectory, "payload");
            if (Directory.Exists(beside))
            {
                source = NormalizeDir(beside);
            }
            else if (HasEmbeddedPayload())
            {
                Console.WriteLine("Payload    : tertanam di installer (single-file), mengekstrak sementara...");
                embeddedTemp = ExtractEmbeddedPayload();
                source = embeddedTemp;
                embeddedSource = true;
            }
            else
            {
                source = NormalizeDir(AppContext.BaseDirectory);
            }
        }

        if (!ValidatePayload(source, out var missing))
        {
            Console.Error.WriteLine($"[GAGAL] Payload tidak lengkap di '{source}'. File hilang: {string.Join(", ", missing)}");
            Console.Error.WriteLine(embeddedSource
                ? "Payload tertanam rusak atau tidak lengkap. Unduh ulang installer single-file dari halaman rilis resmi."
                : "Sertakan folder 'payload' di samping AuroraAudio.Setup.exe, gunakan --source, atau gunakan installer single-file resmi.");
            return 1;
        }

        string target = NormalizeDir(o.InstallDir ?? DefaultInstallDir);
        if (string.Equals(source, target, StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine("[GAGAL] Folder payload dan folder instalasi sama. Jalankan installer dari folder paket, bukan dari folder tujuan.");
            return 1;
        }
        if (o.Sandbox && o.InstallDir == null)
        {
            Console.Error.WriteLine("[GAGAL] --sandbox membutuhkan --dir.");
            return 1;
        }
        if (Path.GetPathRoot(target)!.TrimEnd('\\').Equals(target, StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine("[GAGAL] Folder instalasi tidak boleh root drive.");
            return 1;
        }

        string selfExe = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, SetupExeName);
        string targetSetup = Path.Combine(target, SetupExeName);
        bool upgrading = File.Exists(Path.Combine(target, AppExeName)) || ReadInstallLocation() != null;

        Console.WriteLine($"Sumber     : {(embeddedSource ? "payload tertanam (single-file)" : source)}");
        Console.WriteLine($"Tujuan     : {target}");
        Console.WriteLine($"Status     : {(upgrading ? "memperbarui instalasi yang ada" : "instalasi baru")}");

        if (!o.DryRun)
        {
            var running = Process.GetProcessesByName("AuroraAudio");
            if (running.Length > 0)
            {
                Console.Error.WriteLine("[GAGAL] Aurora Audio sedang berjalan. Tutup aplikasi terlebih dahulu lalu jalankan installer lagi.");
                return 1;
            }
        }

        if (!o.Silent && !o.DryRun)
        {
            Console.WriteLine();
            Console.WriteLine("Rencana:");
            Console.WriteLine($"  - Menyalin aplikasi ke {target}");
            if (!o.Sandbox)
            {
                Console.WriteLine($"  - Shortcut Start Menu : {StartMenuShortcut}");
                if (!o.NoDesktopShortcut) Console.WriteLine($"  - Shortcut Desktop    : {DesktopShortcut}");
                Console.WriteLine("  - Entri Uninstall di HKCU (Apps & features, tanpa admin)");
                Console.WriteLine("  - Startup Windows tidak diaktifkan otomatis (atur dari halaman Settings)");
            }
            else
            {
                Console.WriteLine("  - Mode sandbox: tidak menulis registry, shortcut, atau APO.");
            }
            Console.WriteLine("  - APO system-wide TIDAK didaftarkan kecuali diminta eksplisit dengan --with-apo dan dikonfirmasi.");
            Console.WriteLine("  - Data pengguna di %LOCALAPPDATA%\\AuroraAudio tidak disentuh.");
            Console.WriteLine();
            if (!Confirm("Lanjutkan instalasi?", true))
            {
                Console.WriteLine("Instalasi dibatalkan oleh pengguna.");
                return 2;
            }
        }

        if (o.DryRun)
        {
            Console.WriteLine("[DRY-RUN] Tidak ada file atau registry yang diubah.");
            return 0;
        }

        long installedBytes = 0;
        int copiedFiles = 0;
        try
        {
            Directory.CreateDirectory(target);
            (copiedFiles, installedBytes) = CopyDirectory(source, target);
            if (!string.Equals(NormalizeDir(selfExe), NormalizeDir(targetSetup), StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(selfExe, targetSetup, overwrite: true);
                installedBytes += new FileInfo(targetSetup).Length;
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[GAGAL] Menyalin file ke '{target}': {ex.Message}");
            if (!IsElevated() && target.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), StringComparison.OrdinalIgnoreCase))
                Console.Error.WriteLine("Folder Program Files membutuhkan hak Administrator; gunakan folder default per-user atau jalankan sebagai Administrator.");
            return 1;
        }

        string appExe = Path.Combine(target, AppExeName);
        if (!o.Sandbox)
        {
            try
            {
                ShortcutHelper.Create(StartMenuShortcut, appExe, target, "Aurora Audio Professional", appExe);
                ShortcutHelper.Create(StartMenuUninstallShortcut, targetSetup, target, "Uninstall Aurora Audio", targetSetup, "--uninstall");
                if (!o.NoDesktopShortcut)
                    ShortcutHelper.Create(DesktopShortcut, appExe, target, "Aurora Audio Professional", appExe);
                WriteUninstallRegistry(target, embeddedSource ? "embedded" : source, targetSetup, installedBytes);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[GAGAL] Menulis shortcut/registry: {ex.Message}");
                return 1;
            }
        }

        Console.WriteLine();
        Console.WriteLine($"[OK] {copiedFiles} file disalin ({installedBytes / (1024.0 * 1024.0):0.0} MB) ke:");
        Console.WriteLine($"     {target}");
        if (!o.Sandbox)
        {
            Console.WriteLine("     Shortcut Start Menu dibuat" + (o.NoDesktopShortcut ? "." : " dan shortcut Desktop dibuat."));
            Console.WriteLine("     Uninstall tersedia di Windows Settings > Apps atau lewat:");
            Console.WriteLine($"       \"{targetSetup}\" --uninstall");
        }
        else
        {
            Console.WriteLine("     [sandbox] Registry, shortcut, dan APO tidak disentuh.");
        }
        Console.WriteLine("     Jalankan AuroraAudio.exe dari folder instalasi untuk memulai.");
        Console.WriteLine("     Catatan: APO system-wide bersifat opsional dan belum diverifikasi pada endpoint nyata (lihat docs/APO_SETUP.md).");

        if (o.WithApo) ApoRegistrar.TryRegister(o, target);

        Console.WriteLine();
        Console.WriteLine("Instalasi selesai.");
        return 0;
    }

    private static (int Files, long Bytes) CopyDirectory(string source, string target)
    {
        int files = 0;
        long bytes = 0;
        foreach (var src in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            string rel = Path.GetRelativePath(source, src);
            if (rel.StartsWith("payload" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
            string dst = Path.Combine(target, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
            if (File.Exists(dst))
            {
                File.SetAttributes(dst, FileAttributes.Normal);
                File.Copy(src, dst, overwrite: true);
            }
            else
            {
                File.Copy(src, dst, overwrite: false);
            }
            files++;
            bytes += new FileInfo(dst).Length;
        }
        return (files, bytes);
    }

    private static void WriteUninstallRegistry(string target, string source, string targetSetup, long installedBytes)
    {
        using var key = Registry.CurrentUser.CreateSubKey(UninstallKeyPath, writable: true);
        key.SetValue("DisplayName", AppName, RegistryValueKind.String);
        key.SetValue("DisplayVersion", Version, RegistryValueKind.String);
        key.SetValue("Publisher", Publisher, RegistryValueKind.String);
        key.SetValue("DisplayIcon", $"\"{Path.Combine(target, AppExeName)}\",0", RegistryValueKind.String);
        key.SetValue("InstallLocation", target, RegistryValueKind.String);
        key.SetValue("InstallSource", source, RegistryValueKind.String);
        key.SetValue("UninstallString", $"\"{targetSetup}\" --uninstall", RegistryValueKind.String);
        key.SetValue("QuietUninstallString", $"\"{targetSetup}\" --uninstall --silent", RegistryValueKind.String);
        key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"), RegistryValueKind.String);
        key.SetValue("EstimatedSize", (int)Math.Max(1, installedBytes / 1024), RegistryValueKind.DWord);
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        key.SetValue("Comments", "Monitor loopback WASAPI + DSP C++20. APO system-wide opsional dan belum diverifikasi.", RegistryValueKind.String);
    }

    private static string? ReadInstallLocation()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(UninstallKeyPath, writable: false);
            return key?.GetValue("InstallLocation") as string;
        }
        catch
        {
            return null;
        }
    }

    // ------------------------------------------------------------------
    // Uninstall
    // ------------------------------------------------------------------
    public static int Uninstall(SetupOptions o)
    {
        Console.WriteLine($"{AppName} {Version} - Uninstaller");
        string? registered = o.Sandbox ? null : ReadInstallLocation();
        string target = NormalizeDir(o.InstallDir ?? registered ?? DefaultInstallDir);
        bool exists = Directory.Exists(target);

        if (o.Sandbox && o.InstallDir == null)
        {
            Console.Error.WriteLine("[GAGAL] --sandbox membutuhkan --dir.");
            return 1;
        }
        if (exists && !LooksLikeInstallDir(target))
        {
            Console.Error.WriteLine($"[GAGAL] '{target}' tidak terlihat seperti folder instalasi Aurora Audio; penghapusan dibatalkan.");
            return 1;
        }

        Console.WriteLine($"Folder     : {target}");
        Console.WriteLine($"Status     : {(exists ? "folder instalasi ditemukan" : "folder instalasi tidak ditemukan (membersihkan entri saja)")}");

        bool removeData = o.RemoveData && !o.Sandbox;
        if (!o.Silent && !o.DryRun)
        {
            if (!Confirm($"Hapus instalasi Aurora Audio di '{target}'?", true))
            {
                Console.WriteLine("Uninstalasi dibatalkan oleh pengguna.");
                return 2;
            }
            if (!o.Sandbox && !removeData)
            {
                Console.Write($"Hapus juga data pengguna (database SQLite & pengaturan) di \"{UserDataDir}\"? [y/N]: ");
                removeData = Console.ReadLine()?.Trim().ToLowerInvariant() is "y" or "ya" or "yes";
            }
        }

        if (o.DryRun)
        {
            Console.WriteLine("[DRY-RUN] Tidak ada file atau registry yang dihapus.");
            return 0;
        }

        if (!o.Sandbox)
        {
            ShortcutHelper.DeleteFile(StartMenuShortcut);
            ShortcutHelper.DeleteFile(StartMenuUninstallShortcut);
            ShortcutHelper.DeleteFile(DesktopShortcut);
            ShortcutHelper.DeleteDirectoryIfEmpty(StartMenuFolder);

            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(UninstallKeyPath, writable: true))
                {
                    key?.DeleteValue("DisplayName", false); // sanity: touch the key before deleting the tree
                }
                Registry.CurrentUser.DeleteSubKeyTree(UninstallKeyPath, throwOnMissingSubKey: false);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[PERINGATAN] Gagal menghapus entri Uninstall HKCU: {ex.Message}");
            }

            try
            {
                using var run = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
                run?.DeleteValue(RunValueName, throwOnMissingValue: false);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[PERINGATAN] Gagal menghapus entri startup HKCU: {ex.Message}");
            }

            ApoRegistrar.TryUnregisterIfOwned(o, target);
        }

        bool leftover = false;
        if (exists)
        {
            try
            {
                foreach (var file in Directory.EnumerateFiles(target, "*", SearchOption.AllDirectories))
                {
                    try
                    {
                        File.SetAttributes(file, FileAttributes.Normal);
                        File.Delete(file);
                    }
                    catch (Exception ex)
                    {
                        leftover = true;
                        Console.WriteLine($"[INFO] File masih terkunci: {Path.GetFileName(file)} ({ex.Message})");
                    }
                }
                foreach (var dir in Directory.EnumerateDirectories(target, "*", SearchOption.AllDirectories)
                             .OrderByDescending(d => d.Length))
                {
                    try { Directory.Delete(dir, recursive: false); } catch { leftover = true; }
                }
                try { Directory.Delete(target, recursive: false); } catch { leftover = true; }
            }
            catch (Exception ex)
            {
                leftover = true;
                Console.WriteLine($"[PERINGATAN] {ex.Message}");
            }
        }

        if (leftover && Directory.Exists(target))
        {
            // The running uninstaller may itself live inside the install folder; remove the rest after exit.
            try
            {
                var psi = new ProcessStartInfo("cmd.exe", $"/c timeout /t 2 /nobreak >nul & rmdir /s /q \"{target}\"")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                Process.Start(psi);
                Console.WriteLine("Sisa folder akan dihapus otomatis beberapa detik setelah proses ini selesai.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[PERINGATAN] Tidak dapat menjadwalkan pembersihan folder: {ex.Message}");
            }
        }

        if (removeData)
        {
            Console.WriteLine($"Menghapus data pengguna: {UserDataDir}");
            TryDeleteUserData(UserDataDir);
        }
        else if (o.Sandbox)
        {
            Console.WriteLine("[sandbox] Data pengguna tidak disentuh.");
        }
        else
        {
            Console.WriteLine("Data pengguna (database SQLite & pengaturan) dipertahankan.");
        }

        Console.WriteLine();
        Console.WriteLine("[OK] Uninstalasi selesai.");
        return 0;
    }

    /// <summary>Refuses to recursively delete arbitrary folders that do not look like an Aurora Audio install.</summary>
    private static bool LooksLikeInstallDir(string dir)
    {
        try
        {
            string full = NormalizeDir(dir);
            string root = NormalizeDir(Path.GetPathRoot(full)!);
            if (full.Length <= root.Length + 1) return false;

            string[] protectedDirs =
            {
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                Path.GetTempPath()
            };
            foreach (var p in protectedDirs)
            {
                if (!string.IsNullOrWhiteSpace(p) && full.Equals(NormalizeDir(p), StringComparison.OrdinalIgnoreCase)) return false;
            }

            return File.Exists(Path.Combine(full, AppExeName))
                   || File.Exists(Path.Combine(full, "AuroraAudio.dll"))
                   || File.Exists(Path.Combine(full, SetupExeName))
                   || File.Exists(Path.Combine(full, "AuroraAudio.Core.dll"));
        }
        catch
        {
            return false;
        }
    }

    private static void TryDeleteUserData(string dir)
    {
        try
        {
            if (!Directory.Exists(dir))
            {
                Console.WriteLine("Folder data pengguna tidak ditemukan; tidak ada yang dihapus.");
                return;
            }
            string expected = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AuroraAudio");
            if (!NormalizeDir(dir).Equals(NormalizeDir(expected), StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine("[PERINGATAN] Folder data tidak dikenal; penghapusan data dilewati.");
                return;
            }
            Directory.Delete(dir, recursive: true);
            Console.WriteLine("Data pengguna dihapus.");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[PERINGATAN] Gagal menghapus data pengguna: {ex.Message}");
        }
    }
}
