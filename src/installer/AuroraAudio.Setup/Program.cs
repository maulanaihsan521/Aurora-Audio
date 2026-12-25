using System.Text;

namespace AuroraAudio.Setup;

internal static class Program
{
    private static int Main(string[] args)
    {
        try
        {
            Console.OutputEncoding = Encoding.UTF8;
        }
        catch
        {
            // Encoding is best-effort when output is redirected or unavailable.
        }

        var options = SetupOptions.Parse(args, out var error);
        if (error != null)
        {
            Console.Error.WriteLine($"[GAGAL] {error}");
            Console.Error.WriteLine("Gunakan --help untuk daftar opsi.");
            return 1;
        }
        if (options.Help)
        {
            SetupOptions.PrintHelp();
            return 0;
        }

        try
        {
            return options.Uninstall
                ? InstallerEngine.Uninstall(options)
                : InstallerEngine.Install(options);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[GAGAL] Kesalahan tak terduga: {ex.Message}");
            return 1;
        }
    }
}
