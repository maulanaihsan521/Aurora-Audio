namespace AuroraAudio.Setup;

/// <summary>Command-line options for the Aurora Audio per-user installer/uninstaller.</summary>
internal sealed class SetupOptions
{
    public bool Uninstall { get; private set; }
    public bool Silent { get; private set; }
    public bool DryRun { get; private set; }
    public bool Sandbox { get; private set; }
    public bool WithApo { get; private set; }
    public bool ConfirmApo { get; private set; }
    public bool RemoveApo { get; private set; }
    public bool NoDesktopShortcut { get; private set; }
    public bool RemoveData { get; private set; }
    public bool Help { get; private set; }
    public string? InstallDir { get; private set; }
    public string? SourceDir { get; private set; }

    public static SetupOptions Parse(string[] args, out string? error)
    {
        var o = new SetupOptions();
        string? err = null;
        for (int i = 0; i < args.Length && err == null; i++)
        {
            string arg = args[i];
            string key = arg;
            string? inline = null;
            int eq = arg.IndexOf('=');
            if (eq > 0)
            {
                key = arg[..eq];
                inline = arg[(eq + 1)..];
            }

            string? NextValue(string option)
            {
                if (inline != null) return inline;
                if (i + 1 >= args.Length)
                {
                    err = $"Opsi {option} membutuhkan sebuah nilai.";
                    return null;
                }
                return args[++i];
            }

            switch (key.ToLowerInvariant())
            {
                case "--uninstall": o.Uninstall = true; break;
                case "--silent": o.Silent = true; break;
                case "--dry-run": o.DryRun = true; break;
                case "--sandbox": o.Sandbox = true; break;
                case "--with-apo": o.WithApo = true; break;
                case "--confirm-apo": o.ConfirmApo = true; break;
                case "--remove-apo": o.RemoveApo = true; break;
                case "--no-desktop-shortcut": o.NoDesktopShortcut = true; break;
                case "--remove-data": o.RemoveData = true; break;
                case "--help":
                case "-h":
                case "/?":
                    o.Help = true; break;
                case "--dir":
                case "--install-dir":
                    o.InstallDir = NextValue(key); break;
                case "--source":
                case "--payload":
                    o.SourceDir = NextValue(key); break;
                default:
                    err = $"Opsi tidak dikenal: {arg}";
                    break;
            }
        }

        if (err == null && o.Sandbox && o.InstallDir == null)
            err = "--sandbox membutuhkan --dir <folder> (tidak menulis registry/shortcut).";
        if (err == null && o.ConfirmApo && !o.WithApo)
            err = "--confirm-apo hanya berlaku bersama --with-apo.";
        if (err == null && o.RemoveApo && !o.Uninstall)
            err = "--remove-apo hanya berlaku bersama --uninstall.";
        error = err;
        return o;
    }

    public static void PrintHelp()
    {
        Console.WriteLine("""
            AURORA AUDIO PROFESSIONAL 1.0.0 - Installer per-user (tanpa admin)

            Installer single-file ini sudah membawa seluruh payload aplikasi (self-contained,
            tanpa perlu .NET terpasang). Cukup jalankan AuroraAudio.Setup.exe dari folder mana pun.

            Pemakaian:
              AuroraAudio.Setup.exe [opsi]

            Opsi instalasi:
              --dir <folder>            Folder instalasi (default: %LOCALAPPDATA%\Programs\AuroraAudio)
              --source <folder>         Folder payload eksternal (opsional; default: payload tertanam,
                                        atau .\payload di samping installer bila folder itu ada)
              --silent                  Tanpa pertanyaan (otomatis penuh; default aman: APO tidak didaftarkan)
              --no-desktop-shortcut     Jangan buat shortcut Desktop
              --dry-run                 Tampilkan rencana tanpa mengubah file/registry
              --with-apo                Minta pendaftaran APO system-wide (opsional, butuh admin,
                                        konfirmasi eksplisit, dan belum terverifikasi pada endpoint nyata)
              --confirm-apo             Konfirmasi untuk pendaftaran APO pada mode --silent (butuh admin)

            Opsi uninstalasi:
              --uninstall               Hapus instalasi (registry HKCU, shortcut, folder program)
              --remove-data             Hapus juga %LOCALAPPDATA%\AuroraAudio (database SQLite/pengaturan)
              --remove-apo              Hapus pendaftaran APO milik instalasi ini (butuh admin)

            Opsi pengujian/QA:
              --sandbox --dir <folder>  Instal/hapus hanya file di folder itu; tidak menulis HKCU,
                                        shortcut, APO, atau data pengguna.

            Contoh:
              AuroraAudio.Setup.exe                 (klik dua kali, konfirmasi sekali, lalu terpasang)
              AuroraAudio.Setup.exe --silent        (otomatis penuh tanpa pertanyaan)
              AuroraAudio.Setup.exe --uninstall --silent
              AuroraAudio.Setup.exe --uninstall --remove-data --silent
            """);
    }
}
